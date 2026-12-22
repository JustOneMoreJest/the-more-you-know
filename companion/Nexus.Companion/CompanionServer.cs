using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Nexus.Companion;

// WebSocket endpoint /ws. The first message must be one of:
//   {"type":"pair","code":"1234-5678","name":"My iPhone"}   -> {"type":"paired","deviceId":...,"secret":...}
//   {"type":"auth","secret":"..."}                          -> {"type":"ready","device":"name"}
// Anything else closes the connection. After sign-in the connection only idles: no video and no input exist yet.
// One phone at a time. Origin must be on the allow-list. Secrets are never logged.
public sealed class CompanionServer
{
    const int MaxFirstMessageBytes = 2048;
    static readonly TimeSpan FirstMessageTimeout = TimeSpan.FromSeconds(10);

    readonly CompanionConfig _config;
    readonly DeviceStore _store;
    readonly PairingManager _pairing;
    readonly Log _log;
    readonly HashSet<string> _origins;
    readonly object _lock = new();
    int _active;
    string? _activeDeviceId;
    CancellationTokenSource? _activeCts;

    public CompanionServer(CompanionConfig config, DeviceStore store, PairingManager pairing, Log log)
    {
        _config = config; _store = store; _pairing = pairing; _log = log;
        _origins = new HashSet<string>(config.AllowedOrigins, StringComparer.OrdinalIgnoreCase);
    }

    public bool HasActiveSession { get { lock (_lock) return _active == 1; } }

    // Emergency disconnect: drops whoever is connected right now.
    public bool DisconnectActive()
    {
        lock (_lock)
        {
            if (_active == 0) return false;
            _activeCts?.Cancel();
            return true;
        }
    }

    // Used when a device is revoked: if that device is connected, drop it immediately.
    public bool DisconnectDevice(string deviceId)
    {
        lock (_lock)
        {
            if (_active == 0 || _activeDeviceId != deviceId) return false;
            _activeCts?.Cancel();
            return true;
        }
    }

    public WebApplication Build(X509Certificate2? certificate, int? portOverride = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Listen(IPAddress.Parse(_config.BindAddress!), portOverride ?? _config.Port, o =>
            {
                if (certificate != null) o.UseHttps(certificate);
            });
        });

        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        app.Map("/ws", HandleAsync);
        return app;
    }

    async Task HandleAsync(HttpContext ctx)
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        var remote = ctx.Connection.RemoteIpAddress;
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        if (!_origins.Contains(origin))
        {
            _log.Warn($"Rejected connection from {remote}: origin not allowed ('{Trim(origin)}')");
            ctx.Response.StatusCode = 403;
            return;
        }

        CancellationTokenSource sessionCts;
        lock (_lock)
        {
            if (_active == 1) { ctx.Response.StatusCode = 409; return; }
            _active = 1;
            _activeDeviceId = null;
            sessionCts = _activeCts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        }

        try
        {
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await RunSessionAsync(ws, remote, sessionCts);
        }
        finally
        {
            lock (_lock) { _active = 0; _activeDeviceId = null; _activeCts = null; }
            sessionCts.Dispose();
        }
    }

    async Task RunSessionAsync(WebSocket ws, IPAddress? remote, CancellationTokenSource session)
    {
        var ct = session.Token;
        try
        {
            using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
            first.CancelAfter(FirstMessageTimeout);
            string? text;
            try { text = await ReceiveFirstTextAsync(ws, first.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { _log.Warn($"No sign-in message from {remote} within {FirstMessageTimeout.TotalSeconds:0}s"); await CloseAsync(ws, WebSocketCloseStatus.PolicyViolation, "Timed out"); return; }
            if (text == null) { await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Expected one small text message"); return; }

            string? type = null, code = null, name = null, secret = null;
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
                string? Get(string p) => root.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                type = Get("type"); code = Get("code"); name = Get("name"); secret = Get("secret");
            }
            catch (JsonException) { await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Bad message"); return; }

            Device? device = null;
            if (type == "pair")
            {
                var (result, id, newSecret) = _pairing.Redeem(code, name);
                if (result != PairResult.Success)
                {
                    _log.Warn($"Pairing failed from {remote}: {result}");
                    await SendAsync(ws, new { type = "error", reason = result.ToString() }, ct);
                    await CloseAsync(ws, WebSocketCloseStatus.PolicyViolation, "Pairing failed");
                    return;
                }
                device = _store.List().First(d => d.Id == id);
                _log.Info($"Paired new device '{device.Name}' ({device.Id}) from {remote}");
                await SendAsync(ws, new { type = "paired", deviceId = id, secret = newSecret }, ct);
            }
            else if (type == "auth")
            {
                device = _store.Authenticate(secret);
                if (device == null)
                {
                    _log.Warn($"Sign-in failed from {remote}: unknown or revoked device");
                    await SendAsync(ws, new { type = "error", reason = "Unauthorized" }, ct);
                    await CloseAsync(ws, WebSocketCloseStatus.PolicyViolation, "Unauthorized");
                    return;
                }
                _log.Info($"Device '{device.Name}' ({device.Id}) signed in from {remote}");
                await SendAsync(ws, new { type = "ready", device = device.Name }, ct);
            }
            else { await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Unknown message type"); return; }

            lock (_lock) _activeDeviceId = device.Id;
            await IdleUntilClosedAsync(ws, ct);
            _log.Info(ct.IsCancellationRequested ? $"Device '{device.Name}' ({device.Id}) disconnected by the PC" : $"Device '{device.Name}' ({device.Id}) disconnected");
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    }

    static async Task<string?> ReceiveFirstTextAsync(WebSocket ws, CancellationToken ct)
    {
        var buf = new byte[MaxFirstMessageBytes + 1];
        int count = 0;
        while (true)
        {
            var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, count, buf.Length - count), ct);
            if (r.MessageType != WebSocketMessageType.Text) return null;
            count += r.Count;
            if (count > MaxFirstMessageBytes) return null;
            if (r.EndOfMessage) return Encoding.UTF8.GetString(buf, 0, count);
        }
    }

    // Cancelling a pending ReceiveAsync aborts the socket without telling the phone why. Instead, when the PC ends the
    // session we send a proper close frame, wait briefly for the phone to answer, then abort if it does not.
    static async Task IdleUntilClosedAsync(WebSocket ws, CancellationToken ct)
    {
        using var reg = ct.Register(() => _ = Task.Run(async () =>
        {
            await CloseAsync(ws, WebSocketCloseStatus.PolicyViolation, "Disconnected by the PC");
            await Task.Delay(2000);
            try { ws.Abort(); } catch (ObjectDisposedException) { }
        }));
        var buf = new byte[1024];
        try
        {
            while (ws.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                var r = await ws.ReceiveAsync(buf, CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    if (ws.State == WebSocketState.CloseReceived)
                        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closed", CancellationToken.None);
                    return;
                }
                // Nothing else is accepted yet: no input, no commands.
            }
        }
        catch (WebSocketException) { }
    }

    static Task SendAsync(WebSocket ws, object message, CancellationToken ct) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, ct);

    static async Task CloseAsync(WebSocket ws, WebSocketCloseStatus status, string reason)
    {
        if (ws.State is not (WebSocketState.Open or WebSocketState.CloseReceived)) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await ws.CloseOutputAsync(status, reason, cts.Token); }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    }

    static string Trim(string s) => s.Length > 80 ? s[..80] : s;

    // Same Windows fix as the spikes: the PEM loader makes an ephemeral key that Schannel rejects,
    // so the certificate is re-imported from PKCS#12.
    // KNOWN ISSUE: on Windows the re-imported private key may be written to the user's key store (%APPDATA%\Microsoft\Crypto).
    // The key storage policy for production is still to be decided.
    public static X509Certificate2 LoadCertificate(string certPath, string keyPath)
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

    public static IReadOnlyList<string> Addresses(WebApplication app) =>
        app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? new List<string>();
}
