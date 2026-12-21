// TEMPORARY capture spike. Not part of the permanent Nexus architecture.
// Sends the primary Windows screen as JPEG frames over WSS. View-only: no input is accepted.
// Uses GDI CopyFromScreen as a simple baseline; Windows.Graphics.Capture may be evaluated later.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

// Usage: dotnet run -- --cert <crt> --key <key> --bind <ip> [--port 8443] [--max-width 1280] [--quality 60] [--fps 10]
static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

var certPath = Arg(args, "--cert");
var keyPath = Arg(args, "--key");
var bind = Arg(args, "--bind") ?? "127.0.0.1";
var port = int.Parse(Arg(args, "--port") ?? "8443");
var maxWidth = Math.Clamp(int.Parse(Arg(args, "--max-width") ?? "1280"), 160, 3840);
var quality = Math.Clamp(int.Parse(Arg(args, "--quality") ?? "60"), 10, 95);
var fps = Math.Clamp(int.Parse(Arg(args, "--fps") ?? "10"), 1, 30);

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
        await HandleAsync(ws, ctx.RequestAborted, maxWidth, quality, fps);
        Console.WriteLine("DISCONNECTED");
    }
    finally { Interlocked.Exchange(ref active, 0); }
});

Console.WriteLine($"Listening on {(certPath != null ? "wss" : "ws")}://{bind}:{port}/ws");
Console.WriteLine($"Session token: {token}");
Console.WriteLine($"Capture: max-width={maxWidth} quality={quality} fps={fps}");
app.Run();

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

static async Task HandleAsync(WebSocket ws, CancellationToken ct, int maxWidth, int quality, int fps)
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
                _ = StreamAsync(ws, streamCts.Token, maxWidth, quality, fps);
            }
            else if (msg == "stream:stop") { streamCts?.Cancel(); streamCts = null; }
            // Anything else is ignored: this spike is view-only.
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    finally { streamCts?.Cancel(); }
}

static async Task StreamAsync(WebSocket ws, CancellationToken ct, int maxWidth, int quality, int fps)
{
    var jpeg = ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg");
    using var encParams = new EncoderParameters(1);
    encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
    var interval = TimeSpan.FromSeconds(1.0 / fps);
    var sw = new System.Diagnostics.Stopwatch();
    long frames = 0, bytes = 0, workMs = 0;
    var started = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        using var ms = new MemoryStream();
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            sw.Restart();
            ms.SetLength(0);
            var (w, h) = Screen.Size();
            using (var full = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(full)) g.CopyFromScreen(0, 0, 0, 0, new Size(w, h));
                if (w > maxWidth)
                {
                    int th = h * maxWidth / w;
                    using var small = new Bitmap(maxWidth, th, PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(full, 0, 0, maxWidth, th);
                    }
                    small.Save(ms, jpeg, encParams);
                }
                else full.Save(ms, jpeg, encParams);
            }
            workMs += sw.ElapsedMilliseconds;
            await ws.SendAsync(ms.GetBuffer().AsMemory(0, (int)ms.Length), WebSocketMessageType.Binary, true, ct);
            frames++; bytes += ms.Length;

            if (frames % 50 == 0)
                Console.WriteLine($"frames={frames} avg capture+encode={workMs / frames} ms avg size={bytes / frames / 1024} KB " +
                                  $"send rate={frames / started.Elapsed.TotalSeconds:F1} fps");

            var wait = interval - sw.Elapsed;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    catch (Exception e) { Console.WriteLine("CAPTURE ERROR: " + e.Message); }
}

static class Screen
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    static Screen() { SetProcessDPIAware(); } // real pixels, not scaled-down logical size

    public static (int w, int h) Size() => (GetSystemMetrics(0), GetSystemMetrics(1));
}
