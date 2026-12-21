// TEMPORARY feasibility spike. Not part of the permanent Nexus architecture.
// Serves WSS on a Tailscale certificate: text echo + generated test-image stream.
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

// Usage: dotnet run -- --cert <file.crt> --key <file.key> --bind <ip> [--port 8443] [--extra-origin <origin>]
static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

var certPath = Arg(args, "--cert");
var keyPath = Arg(args, "--key");
var bind = Arg(args, "--bind") ?? "127.0.0.1";
var port = int.Parse(Arg(args, "--port") ?? "8443");

var allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "https://justonemorejest.github.io" };
var extra = Arg(args, "--extra-origin");
if (extra != null) allowedOrigins.Add(extra);

// Per-run token: blocks other tailnet devices/pages that don't know it.
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

var builder = WebApplication.CreateBuilder();
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Listen(System.Net.IPAddress.Parse(bind), port, o =>
    {
        if (certPath != null && keyPath != null)
            o.UseHttps(LoadCertificate(certPath, keyPath));
        else
            Console.WriteLine("WARNING: no --cert/--key given; serving plain HTTP/WS (local testing only).");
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
    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    Console.WriteLine($"CONNECTED from {ctx.Connection.RemoteIpAddress} origin={origin}");
    await HandleAsync(ws, ctx.RequestAborted);
    Console.WriteLine("DISCONNECTED");
});

Console.WriteLine($"Listening on {(certPath != null ? "wss" : "ws")}://{bind}:{port}/ws");
Console.WriteLine($"Session token: {token}");
Console.WriteLine($"Allowed origins: {string.Join(", ", allowedOrigins)}");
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

static async Task HandleAsync(WebSocket ws, CancellationToken ct)
{
    CancellationTokenSource? streamCts = null;
    var sendLock = new SemaphoreSlim(1, 1);
    var buf = new byte[4096];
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

            if (msg == "stream:start")
            {
                streamCts?.Cancel();
                streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _ = StreamAsync(ws, sendLock, streamCts.Token);
            }
            else if (msg == "stream:stop") streamCts?.Cancel();
            else
            {
                await sendLock.WaitAsync(ct);
                try { await ws.SendAsync(Encoding.UTF8.GetBytes("echo:" + msg), WebSocketMessageType.Text, true, ct); }
                finally { sendLock.Release(); }
            }
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    finally { streamCts?.Cancel(); }
}

static async Task StreamAsync(WebSocket ws, SemaphoreSlim sendLock, CancellationToken ct)
{
    try
    {
        for (int n = 0; !ct.IsCancellationRequested && ws.State == WebSocketState.Open; n++)
        {
            var frame = TestFrame.Bmp(n);
            await sendLock.WaitAsync(ct);
            try { await ws.SendAsync(frame, WebSocketMessageType.Binary, true, ct); }
            finally { sendLock.Release(); }
            await Task.Delay(100, ct); // ~10 fps
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
}

static class TestFrame
{
    const int W = 320, H = 180;

    // Uncompressed 24-bit BMP with a moving bar, so no imaging dependency is needed.
    public static byte[] Bmp(int n)
    {
        int stride = W * 3; // 960, already a multiple of 4
        var data = new byte[54 + stride * H];
        void P32(int o, int v) { data[o] = (byte)v; data[o + 1] = (byte)(v >> 8); data[o + 2] = (byte)(v >> 16); data[o + 3] = (byte)(v >> 24); }
        data[0] = (byte)'B'; data[1] = (byte)'M';
        P32(2, data.Length); P32(10, 54); P32(14, 40); P32(18, W); P32(22, H);
        data[26] = 1; data[28] = 24; P32(34, stride * H);
        int bar = n * 6 % W;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int o = 54 + (H - 1 - y) * stride + x * 3;
                bool inBar = x >= bar && x < bar + 20;
                data[o] = inBar ? (byte)255 : (byte)(x * 255 / W);
                data[o + 1] = inBar ? (byte)255 : (byte)(y * 255 / H);
                data[o + 2] = inBar ? (byte)255 : (byte)64;
            }
        return data;
    }
}
