// TEMPORARY audio spike. Not part of the permanent Nexus architecture.
// Answers three questions: (1) can we capture what the PC plays (WASAPI loopback), (2) can we mute the PC's speakers and still
// capture it ("phone only"), (3) does the audio play on the iPhone (Opus over a WebSocket, decoded with WebCodecs).
//
//   dotnet run -- list
//   dotnet run -- mute-test [--device <name part>]
//   dotnet run -- serve --cert <crt> --key <key> --bind <ip> [--port 8444] [--device <name part>] [--phone-only] [--source tone] [--bitrate 128]
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Concentus;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

var mode = args.Length > 0 ? args[0] : "";
if (mode is not ("list" or "mute-test" or "serve"))
{
    Console.WriteLine("Usage: list | mute-test [--device <name>] | serve --cert <crt> --key <key> --bind <ip> [--port 8444] [--device <name>] [--phone-only] [--source tone] [--bitrate 128]");
    return 1;
}

// Crash recovery: if an earlier run muted the speakers and died, put them back first.
MuteGuard.RestoreLeftover();

if (mode == "list")
{
    using var en = new MMDeviceEnumerator();
    foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
    {
        Console.WriteLine(flow == DataFlow.Render ? "Output devices (can be captured with loopback):" : "Input devices (microphones):");
        var def = en.HasDefaultAudioEndpoint(flow, Role.Multimedia) ? en.GetDefaultAudioEndpoint(flow, Role.Multimedia).ID : "";
        foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
            Console.WriteLine($"  {(d.ID == def ? "*" : " ")} {d.FriendlyName}  (muted: {d.AudioEndpointVolume.Mute}, volume: {d.AudioEndpointVolume.MasterVolumeLevelScalar:P0})");
    }
    Console.WriteLine("* = default");
    return 0;
}

var deviceName = Arg(args, "--device");
if (mode == "mute-test") return MuteTest.Run(deviceName);

// ---- serve ----
var certPath = Arg(args, "--cert");
var keyPath = Arg(args, "--key");
var bind = Arg(args, "--bind") ?? "127.0.0.1";
var port = int.Parse(Arg(args, "--port") ?? "8444");
var bitrate = Math.Clamp(int.Parse(Arg(args, "--bitrate") ?? "128"), 16, 510) * 1000;
var phoneOnly = args.Contains("--phone-only");
var tone = Arg(args, "--source") == "tone";
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
var active = 0; // one listener at a time

var builder = WebApplication.CreateBuilder();
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Listen(System.Net.IPAddress.Parse(bind), port, o =>
    {
        if (certPath != null && keyPath != null) o.UseHttps(LoadCertificate(certPath, keyPath));
        else Console.WriteLine("WARNING: no --cert/--key given; serving plain HTTP (the phone will not run WebCodecs without HTTPS).");
    });
});
var app = builder.Build();
app.UseWebSockets();

// The test page is served by this program itself, so it is not part of the public website.
app.MapGet("/", (HttpContext ctx) =>
{
    if (ctx.Request.Query["t"] != token) return Results.StatusCode(403);
    return Results.File(Path.Combine(AppContext.BaseDirectory, "audio-test.html"), "text/html");
});

app.Map("/ws", async ctx =>
{
    var origin = ctx.Request.Headers.Origin.ToString();
    var scheme = certPath != null ? "https" : "http";
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    if (!string.Equals(origin, $"{scheme}://{ctx.Request.Host}", StringComparison.OrdinalIgnoreCase) || ctx.Request.Query["t"] != token)
    {
        Console.WriteLine($"REJECTED origin='{origin}' from {ctx.Connection.RemoteIpAddress}");
        ctx.Response.StatusCode = 403;
        return;
    }
    if (Interlocked.CompareExchange(ref active, 1, 0) != 0) { ctx.Response.StatusCode = 409; return; }
    MuteGuard? guard = null;
    try
    {
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        Console.WriteLine($"CONNECTED from {ctx.Connection.RemoteIpAddress}");
        using var device = tone ? null : AudioSource.FindRenderDevice(deviceName);
        if (phoneOnly && device != null) { guard = MuteGuard.Mute(device); Console.WriteLine($"PC speakers muted ({device.FriendlyName}); they are restored on disconnect."); }
        await AudioStreamer.RunAsync(ws, device, tone, bitrate, ctx.RequestAborted);
        Console.WriteLine("DISCONNECTED");
    }
    finally
    {
        guard?.Dispose();
        Interlocked.Exchange(ref active, 0);
    }
});

// Also restore on Ctrl+C / normal exit.
Console.CancelKeyPress += (_, _) => MuteGuard.RestoreLeftover();
AppDomain.CurrentDomain.ProcessExit += (_, _) => MuteGuard.RestoreLeftover();

var host = bind == "0.0.0.0" ? "localhost" : bind;
Console.WriteLine($"Open on the phone: {(certPath != null ? "https" : "http")}://{host}:{port}/?t={token}");
Console.WriteLine($"Source: {(tone ? "test tone" : AudioSource.FindRenderDevice(deviceName).FriendlyName)}; Opus {bitrate / 1000} kbps; phone-only: {phoneOnly}");
app.Run();
return 0;

static X509Certificate2 LoadCertificate(string certPath, string keyPath)
{
    var certificate = X509Certificate2.CreateFromPemFile(certPath, keyPath);
    if (!OperatingSystem.IsWindows()) return certificate;
    using (certificate)
    {
        var pfx = certificate.Export(X509ContentType.Pkcs12);
        try { return new X509Certificate2(pfx); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }
}

static class AudioSource
{
    public static MMDevice FindRenderDevice(string? namePart)
    {
        using var en = new MMDeviceEnumerator();
        if (namePart == null) return en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var match = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .FirstOrDefault(d => d.FriendlyName.Contains(namePart, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new InvalidOperationException($"No output device matching '{namePart}'. Run 'list'.");
    }

    public static float Peak(float[] samples, int count)
    {
        float p = 0;
        for (int i = 0; i < count; i++) p = Math.Max(p, Math.Abs(samples[i]));
        return p;
    }
}

// Mutes one output device and always puts it back. The original state is written to disk first so a crash can be repaired on the next start.
sealed class MuteGuard : IDisposable
{
    static readonly string RestoreFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusCompanion", "audio-restore.json");
    readonly string _deviceId;
    bool _done;

    MuteGuard(string deviceId) { _deviceId = deviceId; }

    public static MuteGuard? Mute(MMDevice device)
    {
        if (device.AudioEndpointVolume.Mute) return null; // already muted by the user: leave it alone
        Directory.CreateDirectory(Path.GetDirectoryName(RestoreFile)!);
        File.WriteAllText(RestoreFile, JsonSerializer.Serialize(new { deviceId = device.ID }));
        device.AudioEndpointVolume.Mute = true;
        return new MuteGuard(device.ID);
    }

    public static void RestoreLeftover()
    {
        try
        {
            if (!File.Exists(RestoreFile)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(RestoreFile));
            var id = doc.RootElement.GetProperty("deviceId").GetString();
            using var en = new MMDeviceEnumerator();
            en.GetDevice(id).AudioEndpointVolume.Mute = false;
            File.Delete(RestoreFile);
            Console.WriteLine("Restored the PC speakers (they were left muted by an earlier run).");
        }
        catch (Exception e) when (e is IOException or JsonException or System.Runtime.InteropServices.COMException or KeyNotFoundException) { }
    }

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        RestoreLeftover();
    }
}

// Measures whether loopback still hears the PC while its speakers are muted. Play music on the PC first.
static class MuteTest
{
    public static int Run(string? deviceName)
    {
        using var device = AudioSource.FindRenderDevice(deviceName);
        Console.WriteLine($"Device: {device.FriendlyName}");
        Console.WriteLine("Play music or a video on this PC now. Measuring for about 9 seconds.");
        var unmuted = Measure(device, "1/3 speakers on");
        MuteGuard? guard = null;
        float muted;
        try
        {
            guard = MuteGuard.Mute(device);
            Console.WriteLine(guard == null ? "(speakers were already muted; test skipped)" : "Speakers muted by the test.");
            muted = Measure(device, "2/3 speakers MUTED");
        }
        finally { guard?.Dispose(); }
        var after = Measure(device, "3/3 speakers restored");
        Console.WriteLine($"Speakers muted now: {device.AudioEndpointVolume.Mute} (should be False)");
        Console.WriteLine($"RESULT: on {unmuted:F3}, muted {muted:F3}, restored {after:F3}.");
        if (unmuted < 0.001f) Console.WriteLine("Nothing was playing, so the test proves nothing. Play something and run it again.");
        else if (muted > unmuted * 0.3f) Console.WriteLine("GOOD: capture still hears the PC while muted. Phone-only is possible on this PC.");
        else Console.WriteLine("BAD: muting also silences the capture (driver-dependent). Phone-only would need a virtual audio cable.");
        return 0;
    }

    static float Measure(MMDevice device, string label)
    {
        float peak = 0;
        using var cap = new WasapiLoopbackCapture(device);
        cap.DataAvailable += (_, e) =>
        {
            if (cap.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat) return;
            var f = new float[e.BytesRecorded / 4];
            Buffer.BlockCopy(e.Buffer, 0, f, 0, e.BytesRecorded);
            peak = Math.Max(peak, AudioSource.Peak(f, f.Length));
        };
        cap.StartRecording();
        Thread.Sleep(3000);
        cap.StopRecording();
        Console.WriteLine($"  {label}: loudest sample {peak:F3}");
        return peak;
    }
}

// Captures the PC audio (or a test tone), encodes it as Opus (48 kHz stereo, 20 ms frames) and sends [4-byte sequence][Opus packet] per frame.
static class AudioStreamer
{
    const int Rate = 48000, Channels = 2, FrameMs = 20, FrameSamples = Rate / 1000 * FrameMs;

    public static async Task RunAsync(WebSocket ws, MMDevice? device, bool tone, int bitrate, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var rx = Task.Run(async () =>
        {
            var buf = new byte[256];
            try { while (ws.State == WebSocketState.Open) { var r = await ws.ReceiveAsync(buf, cts.Token); if (r.MessageType == WebSocketMessageType.Close) break; } }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            cts.Cancel();
        });

        using var encoder = OpusCodecFactory.CreateEncoder(Rate, Channels, Concentus.Enums.OpusApplication.OPUS_APPLICATION_AUDIO);
        encoder.Bitrate = bitrate;

        ISampleProvider source;
        WasapiLoopbackCapture? capture = null;
        BufferedWaveProvider? buffered = null;
        if (tone) source = new SignalGenerator(Rate, Channels) { Type = SignalGeneratorType.Sin, Frequency = 440, Gain = 0.2 };
        else
        {
            capture = new WasapiLoopbackCapture(device);
            buffered = new BufferedWaveProvider(capture.WaveFormat) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1), ReadFully = false };
            capture.DataAvailable += (_, e) => buffered.AddSamples(e.Buffer, 0, e.BytesRecorded);
            ISampleProvider sp = buffered.ToSampleProvider();
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            else if (sp.WaveFormat.Channels > 2) sp = new MultiplexingSampleProvider(new[] { sp }, 2); // extra channels are dropped in this spike
            if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
            source = sp;
            capture.StartRecording();
        }

        try
        {
            var floats = new float[FrameSamples * Channels];
            var pcm = new short[FrameSamples * Channels];
            var packet = new byte[4000];
            var send = new byte[4 + packet.Length];
            uint seq = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long sentBytes = 0, lastReport = 0;
            while (!cts.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                // Loopback delivers nothing while the PC is silent, so a short read is padded with silence to keep the timing steady.
                int got = source.Read(floats, 0, floats.Length);
                Array.Clear(floats, got, floats.Length - got);
                for (int i = 0; i < floats.Length; i++) pcm[i] = (short)Math.Clamp((int)Math.Round(floats[i] * 32767f), short.MinValue, short.MaxValue);
                int n = encoder.Encode(pcm, FrameSamples, packet, packet.Length);
                BitConverter.TryWriteBytes(send, seq++);
                Buffer.BlockCopy(packet, 0, send, 4, n);
                await ws.SendAsync(new ArraySegment<byte>(send, 0, 4 + n), WebSocketMessageType.Binary, true, cts.Token);
                sentBytes += n + 4;
                if (clock.ElapsedMilliseconds - lastReport >= 5000)
                {
                    Console.WriteLine($"  sent {seq} frames, about {sentBytes * 8 / Math.Max(1, clock.ElapsedMilliseconds)} kbps");
                    lastReport = clock.ElapsedMilliseconds;
                }
                // Pace to real time: frame number x 20 ms.
                var wait = (int)(seq * FrameMs - clock.ElapsedMilliseconds);
                if (wait > 0) await Task.Delay(wait, cts.Token);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
        finally
        {
            capture?.StopRecording();
            capture?.Dispose();
            cts.Cancel();
            await rx;
        }
    }
}
