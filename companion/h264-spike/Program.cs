// TEMPORARY H.264 spike. Not part of the permanent Nexus architecture.
// Runs ffmpeg (separate, user-installed program) to capture + encode H.264, splits the Annex B stream into
// access units, and sends each as a binary WebSocket message: [flags byte (1 = keyframe)] + Annex B data.
// View-only: no input is accepted. ffmpeg arguments come only from this program's command line, never the client.
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

// Usage: dotnet run -- --cert <crt> --key <key> --bind <ip> [--port 8443] [--ffmpeg <path>] [--source desktop|test]
//        [--encoder libx264|h264_nvenc|libopenh264|h264_mf] [--width 1280] [--fps 15] [--bitrate 2500]
static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

var certPath = Arg(args, "--cert");
var keyPath = Arg(args, "--key");
var bind = Arg(args, "--bind") ?? "127.0.0.1";
var port = int.Parse(Arg(args, "--port") ?? "8443");
var cfg = new EncoderConfig(
    Ffmpeg: Arg(args, "--ffmpeg") ?? "ffmpeg",
    Source: Arg(args, "--source") ?? "desktop",
    Encoder: Arg(args, "--encoder") ?? "libx264",
    Width: Math.Clamp(int.Parse(Arg(args, "--width") ?? "1280"), 160, 3840) / 2 * 2,
    Fps: Math.Clamp(int.Parse(Arg(args, "--fps") ?? "15"), 1, 30),
    BitrateKbps: Math.Clamp(int.Parse(Arg(args, "--bitrate") ?? "2500"), 100, 20000));
if (cfg.Source is not ("desktop" or "test")) { Console.WriteLine("--source must be desktop or test"); return 1; }
if (cfg.Encoder is not ("libx264" or "h264_nvenc" or "libopenh264" or "h264_mf")) { Console.WriteLine("--encoder must be libx264, h264_nvenc, libopenh264 or h264_mf"); return 1; }

var allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "https://justonemorejest.github.io" };
var extra = Arg(args, "--extra-origin");
if (extra != null) allowedOrigins.Add(extra);

// Per-run token: blocks other tailnet devices/pages that don't know it.
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
var active = 0; // only one viewer at a time

var builder = WebApplication.CreateBuilder();
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Listen(System.Net.IPAddress.Parse(bind), port, o =>
    {
        if (certPath != null && keyPath != null) o.UseHttps(LoadCertificate(certPath, keyPath));
        else Console.WriteLine("WARNING: no --cert/--key given; serving plain HTTP/WS (local testing only).");
    });
});

var app = builder.Build();
app.UseWebSockets();

app.Map("/ws", async ctx =>
{
    var origin = ctx.Request.Headers.Origin.ToString();
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    if (!allowedOrigins.Contains(origin) || ctx.Request.Query["t"] != token)
    {
        Console.WriteLine($"REJECTED origin='{origin}' from {ctx.Connection.RemoteIpAddress}");
        ctx.Response.StatusCode = 403;
        return;
    }
    if (Interlocked.CompareExchange(ref active, 1, 0) != 0) { ctx.Response.StatusCode = 409; return; }
    try
    {
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        Console.WriteLine($"CONNECTED from {ctx.Connection.RemoteIpAddress}");
        await HandleAsync(ws, ctx.RequestAborted, cfg);
        Console.WriteLine("DISCONNECTED");
    }
    finally { Interlocked.Exchange(ref active, 0); }
});

Console.WriteLine($"Listening on {(certPath != null ? "wss" : "ws")}://{bind}:{port}/ws");
Console.WriteLine($"Session token: {token}");
Console.WriteLine($"Config: {cfg}");
app.Run();
return 0;

static X509Certificate2 LoadCertificate(string certPath, string keyPath)
{
    var certificate = X509Certificate2.CreateFromPemFile(certPath, keyPath);
    if (!OperatingSystem.IsWindows()) return certificate;

    // Schannel cannot use the ephemeral key created by the PEM loader.
    using (certificate)
    {
        var pfx = certificate.Export(X509ContentType.Pkcs12);
        try { return new X509Certificate2(pfx); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }
}

static async Task HandleAsync(WebSocket ws, CancellationToken ct, EncoderConfig cfg)
{
    CancellationTokenSource? streamCts = null;
    var buf = new byte[1024];
    try
    {
        while (ws.State == WebSocketState.Open)
        {
            var r = await ws.ReceiveAsync(buf, ct);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closed", ct);
                break;
            }
            if (r.MessageType != WebSocketMessageType.Text || !r.EndOfMessage) continue;
            var msg = Encoding.UTF8.GetString(buf, 0, r.Count);

            if (msg == "stream:start" && streamCts == null)
            {
                streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _ = StreamAsync(ws, streamCts.Token, cfg);
            }
            else if (msg == "stream:stop") { streamCts?.Cancel(); streamCts = null; }
            // Anything else is ignored: this spike is view-only.
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    finally { streamCts?.Cancel(); }
}

static async Task StreamAsync(WebSocket ws, CancellationToken ct, EncoderConfig cfg)
{
    Process? proc = null;
    try
    {
        var psi = new ProcessStartInfo(cfg.Ffmpeg)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in cfg.BuildArgs()) psi.ArgumentList.Add(a);
        proc = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg did not start");
        var errTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await proc.StandardError.ReadLineAsync()) != null) Console.WriteLine("[ffmpeg] " + line);
        });

        var splitter = new AccessUnitSplitter();
        var pending = new Queue<byte[]>();
        var gate = new object();
        bool needKey = false;
        long frames = 0, bytes = 0, dropped = 0;
        var started = Stopwatch.StartNew();

        // Reader: parse ffmpeg output into frames. If the network can't keep up, drop frames until the next keyframe
        // (dropping a non-key frame would corrupt the picture) instead of building up delay.
        var reader = Task.Run(async () =>
        {
            var chunk = new byte[64 * 1024];
            var stdout = proc.StandardOutput.BaseStream;
            int n;
            while ((n = await stdout.ReadAsync(chunk, ct)) > 0)
            {
                foreach (var au in splitter.Push(chunk.AsSpan(0, n)))
                {
                    bool key = au[0] == 1;
                    lock (gate)
                    {
                        if (pending.Count > 5) { pending.Clear(); needKey = true; dropped++; }
                        if (needKey && !key) { dropped++; continue; }
                        if (key) needKey = false;
                        pending.Enqueue(au);
                    }
                }
            }
        }, ct);

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open && !(reader.IsCompleted && pending.Count == 0))
        {
            byte[]? au;
            lock (gate) au = pending.Count > 0 ? pending.Dequeue() : null;
            if (au == null) { await Task.Delay(2, ct); continue; }
            await ws.SendAsync(au, WebSocketMessageType.Binary, true, ct);
            frames++; bytes += au.Length;
            if (frames % 100 == 0)
                Console.WriteLine($"frames={frames} dropped={dropped} avg size={bytes / frames / 1024.0:F1} KB " +
                                  $"bitrate={bytes * 8 / 1000.0 / started.Elapsed.TotalSeconds:F0} kbps " +
                                  $"send rate={frames / started.Elapsed.TotalSeconds:F1} fps");
        }
        if (reader.IsFaulted) Console.WriteLine("READER ERROR: " + reader.Exception?.GetBaseException().Message);
        await Task.WhenAny(errTask, Task.Delay(500));
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    catch (Exception e) { Console.WriteLine("STREAM ERROR: " + e.Message); }
    finally
    {
        try { if (proc is { HasExited: false }) proc.Kill(entireProcessTree: true); } catch { }
        proc?.Dispose();
    }
}

record EncoderConfig(string Ffmpeg, string Source, string Encoder, int Width, int Fps, int BitrateKbps)
{
    public List<string> BuildArgs()
    {
        var a = new List<string> { "-hide_banner", "-loglevel", "warning" };
        if (Source == "desktop") a.AddRange(new[] { "-f", "gdigrab", "-framerate", Fps.ToString(), "-draw_mouse", "1", "-i", "desktop" });
        else a.AddRange(new[] { "-re", "-f", "lavfi", "-i", $"testsrc2=size=1280x720:rate={Fps}" });

        a.AddRange(new[] { "-vf", $"scale={Width}:-2,format=yuv420p", "-c:v", Encoder });
        if (Encoder == "libx264")
            a.AddRange(new[] { "-preset", "ultrafast", "-tune", "zerolatency", "-profile:v", "baseline", "-level", "4.0",
                               "-x264-params", "aud=1:repeat-headers=1" });
        else if (Encoder == "h264_nvenc")
            // Without a global header these encoders are expected to repeat SPS/PPS in-band; h264_metadata adds the AUDs.
            a.AddRange(new[] { "-preset", "p1", "-tune", "ll", "-rc", "cbr", "-zerolatency", "1",
                               "-bsf:v", "h264_metadata=aud=insert" });
        else if (Encoder == "libopenh264")
            a.AddRange(new[] { "-profile:v", "constrained_baseline",
                               "-bsf:v", "h264_metadata=aud=insert" });
        else
            a.AddRange(new[] { "-rate_control", "cbr", "-bsf:v", "h264_metadata=aud=insert" });
        a.AddRange(new[] { "-b:v", $"{BitrateKbps}k", "-maxrate", $"{BitrateKbps}k", "-bufsize", $"{BitrateKbps / 2}k",
                           "-g", (Fps * 2).ToString(), "-bf", "0", "-f", "h264", "pipe:1" });
        return a;
    }
}

// Splits an Annex B H.264 byte stream into access units. Each unit begins with an Access Unit Delimiter (NAL type 9),
// which ffmpeg is told to insert. Output message: [1 = contains IDR slice, else 0] + the unit's bytes.
// The newest unit is held back until the next AUD arrives (adds up to one frame of delay).
sealed class AccessUnitSplitter
{
    readonly List<byte> _buf = new();

    public IEnumerable<byte[]> Push(ReadOnlySpan<byte> data)
    {
        foreach (var b in data) _buf.Add(b);
        var result = new List<byte[]>();
        while (true)
        {
            int first = FindAud(0);
            if (first < 0) { if (_buf.Count > 4 * 1024 * 1024) _buf.Clear(); break; }
            int second = FindAud(first + 4);
            if (second < 0) { if (first > 0) _buf.RemoveRange(0, first); break; }
            result.Add(Pack(first, second));
            _buf.RemoveRange(0, second);
        }
        return result;
    }

    // Returns the index of a 4-byte start code 00 00 00 01 followed by an AUD NAL (type 9), or -1.
    int FindAud(int from)
    {
        for (int i = from; i + 4 < _buf.Count; i++)
            if (_buf[i] == 0 && _buf[i + 1] == 0 && _buf[i + 2] == 0 && _buf[i + 3] == 1 && (_buf[i + 4] & 0x1f) == 9)
                return i;
        return -1;
    }

    byte[] Pack(int start, int end)
    {
        var msg = new byte[1 + end - start];
        _buf.CopyTo(start, msg, 1, end - start);
        bool key = false;
        for (int i = start; i + 3 < end && !key; i++)
        {
            int nal = -1;
            if (_buf[i] == 0 && _buf[i + 1] == 0 && _buf[i + 2] == 1) nal = _buf[i + 3] & 0x1f;
            if (nal == 5) key = true;
        }
        msg[0] = (byte)(key ? 1 : 0);
        return msg;
    }
}
