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
// Anything else closes the connection. After sign-in the phone may send {"type":"video","action":"start"|"stop"}; the PC
// answers {"type":"video","state":"started"|"stopped"|"error","reason":...} and sends H.264 frames as binary messages
// ([1 = keyframe, else 0] + Annex B access unit). View only: no input exists yet.
// One phone at a time. Origin must be on the allow-list. Secrets are never logged.
public sealed class CompanionServer
{
    const int MaxFirstMessageBytes = 2048;
    const int MaxCommandBytes = 1024;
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
    readonly VideoSourceFactory? _video;
    readonly IInputInjector? _input;
    readonly IAudioBackend? _audio;

    // video: null means video is unavailable (e.g. ffmpeg missing or not allowed by the settings).
    public CompanionServer(CompanionConfig config, DeviceStore store, PairingManager pairing, Log log, VideoSourceFactory? video = null, IInputInjector? input = null, IAudioBackend? audio = null)
    {
        _config = config; _store = store; _pairing = pairing; _log = log; _video = video; _input = input; _audio = audio;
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
            await ConnectedAsync(ws, device, ct);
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
    async Task ConnectedAsync(WebSocket ws, Device device, CancellationToken ct)
    {
        using var sendLock = new SemaphoreSlim(1);
        async ValueTask Send(ReadOnlyMemory<byte> data, WebSocketMessageType type, CancellationToken c)
        {
            await sendLock.WaitAsync(c);
            try { await ws.SendAsync(data, type, true, c); } finally { sendLock.Release(); }
        }
        ValueTask SendJson(object o, CancellationToken c) => Send(JsonSerializer.SerializeToUtf8Bytes(o), WebSocketMessageType.Text, c);

        CancellationTokenSource? videoCts = null;
        Task? videoTask = null;

        async Task StopVideoAsync()
        {
            var cts = videoCts; var task = videoTask;
            videoCts = null; videoTask = null;
            if (cts == null) return;
            cts.Cancel();
            try { await task!; } catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException) { }
            cts.Dispose();
        }

        async Task StartVideoAsync()
        {
            if (videoTask is { IsCompleted: true }) await StopVideoAsync(); // the encoder ended by itself earlier
            if (videoCts != null) { await SendJson(new { type = "video", state = "started" }, ct); return; }
            if (_video == null) { await SendJson(new { type = "video", state = "error", reason = "VideoUnavailable" }, ct); return; }
            IVideoSource source;
            try { source = _video(); }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                _log.Error($"Could not start the video encoder: {e.Message}");
                await SendJson(new { type = "video", state = "error", reason = "VideoFailed" }, ct);
                return;
            }
            var cts = videoCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await SendJson(new { type = "video", state = "started" }, ct);
            _log.Info($"Video started for '{device.Name}' ({device.Id})");
            videoTask = Task.Run(async () =>
            {
                var pump = new VideoPump(source, (frame, c) => Send(frame, WebSocketMessageType.Binary, c));
                try { await pump.RunAsync(cts.Token); }
                catch (OperationCanceledException) { }
                catch (Exception e) when (e is IOException or WebSocketException or ObjectDisposedException or InvalidOperationException)
                { if (!cts.IsCancellationRequested) _log.Warn($"Video stopped: {e.Message}"); }
                finally
                {
                    source.Dispose();
                    _log.Info($"Video ended (frames sent={pump.Frames}, dropped={pump.Dropped})");
                }
                // The encoder ended by itself (e.g. ffmpeg crashed): tell the phone.
                if (!cts.IsCancellationRequested)
                    try { await SendJson(new { type = "video", state = "error", reason = "VideoEnded" }, ct); } catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            });
        }

        CancellationTokenSource? audioCts = null;
        Task? audioTask = null;
        IAudioSession? audioSession = null;

        async Task StopAudioAsync()
        {
            var cts = audioCts; var task = audioTask; var session = audioSession;
            audioCts = null; audioTask = null; audioSession = null;
            if (cts == null) return;
            cts.Cancel();
            try { await task!; } catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException) { }
            session?.Dispose(); // also puts the PC speakers back if the session had muted them
            cts.Dispose();
        }

        async Task HandleAudioAsync(AudioCommand cmd)
        {
            if (_audio == null) { await SendJson(new { type = "audio", state = "error", reason = "AudioUnavailable" }, ct); return; }
            if (cmd.Action == "list")
            {
                try { await SendJson(new { type = "audio", state = "devices", devices = _audio.List().Select(d => new { id = d.Id, name = d.Name, kind = d.Kind, isDefault = d.IsDefault }) }, ct); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
                { _log.Error($"Could not list audio devices: {e.Message}"); await SendJson(new { type = "audio", state = "error", reason = "AudioFailed" }, ct); }
            }
            else if (cmd.Action == "stop") { await StopAudioAsync(); await SendJson(new { type = "audio", state = "stopped" }, ct); }
            else
            {
                await StopAudioAsync(); // choosing a new source replaces the old one
                IAudioSession session;
                try { session = _audio.Open(cmd.DeviceId, !cmd.PcOutput); }
                catch (FileNotFoundException) { await SendJson(new { type = "audio", state = "error", reason = "DeviceNotFound" }, ct); return; }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or IOException)
                { _log.Error($"Could not start audio: {e.Message}"); await SendJson(new { type = "audio", state = "error", reason = "AudioFailed" }, ct); return; }
                var cts = audioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                audioSession = session;
                await SendJson(new { type = "audio", state = "started", pcOutput = cmd.PcOutput }, ct);
                _log.Info($"Audio started for '{device.Name}' ({device.Id}); PC speakers {(cmd.PcOutput ? "stay on" : "muted while listening")}");
                audioTask = Task.Run(async () =>
                {
                    try { await session.RunAsync((frame, c) => Send(frame, WebSocketMessageType.Binary, c), cts.Token); }
                    catch (OperationCanceledException) { }
                    catch (Exception e) when (e is IOException or WebSocketException or ObjectDisposedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                    { if (!cts.IsCancellationRequested) _log.Warn($"Audio stopped: {e.Message}"); }
                    if (!cts.IsCancellationRequested)
                        try { await SendJson(new { type = "audio", state = "error", reason = "AudioEnded" }, ct); } catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
                });
            }
        }

        using var reg = ct.Register(() => _ = Task.Run(async () =>
        {
            await CloseAsync(ws, WebSocketCloseStatus.PolicyViolation, "Disconnected by the PC");
            await Task.Delay(2000);
            try { ws.Abort(); } catch (ObjectDisposedException) { }
        }));
        // Tell the phone where the pointer is (about 20 times a second, only when it changed) so it can draw or follow it.
        using var cursorCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (_input != null)
            _ = Task.Run(async () =>
            {
                (int X, int Y, string Shape, int Size)? last = null;
                try
                {
                    while (!cursorCts.IsCancellationRequested)
                    {
                        (int X, int Y)? now = null;
                        try { now = _input.CursorPosition(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                        if (now != null)
                        {
                            string shape = "arrow";
                            try { shape = _input.CursorShape(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                            int size = 32;
                            try { size = _input.CursorSize(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                            var cur = (now.Value.X, now.Value.Y, shape, size);
                            if (cur != last) { last = cur; await SendJson(new { type = "cursor", x = cur.Item1, y = cur.Item2, shape, size }, cursorCts.Token); }
                        }
                        await Task.Delay(50, cursorCts.Token);
                    }
                }
                catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException) { }
            });
        var buf = new byte[MaxCommandBytes + 1];
        var held = new HashSet<string>();
        bool inputLogged = false, inputRefused = false;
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
                if (ws.State != WebSocketState.Open) continue;
                if (r.MessageType != WebSocketMessageType.Text || !r.EndOfMessage || r.Count > MaxCommandBytes)
                { await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Expected a small text message"); continue; }

                string? action = null;
                InputCommand? input = null;
                AudioCommand? audioCmd = null;
                bool audioBad = false;
                try
                {
                    using var doc = JsonDocument.Parse(buf.AsMemory(0, r.Count));
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("type", out var t))
                    {
                        if (t.GetString() == "video" && root.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String) action = a.GetString();
                        else if (t.GetString() == "input") input = InputCommand.Parse(root);
                        else if (AudioCommand.IsAudio(root)) { audioCmd = AudioCommand.Parse(root); audioBad = audioCmd == null; }
                    }
                }
                catch (JsonException) { }

                if (audioCmd != null) await HandleAudioAsync(audioCmd);
                else if (audioBad) await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Invalid audio command");
                else if (input != null)
                {
                    if (_input == null) { if (!inputRefused) { inputRefused = true; await SendJson(new { type = "input", state = "unavailable" }, ct); } continue; }
                    if (!inputLogged) { inputLogged = true; _log.Info($"Remote input started from '{device.Name}' ({device.Id})"); }
                    try { input.Apply(_input, held); }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                    { _log.Warn($"Input failed: {e.Message}"); }
                }
                else if (action == "start") await StartVideoAsync();
                else if (action == "stop") { await StopVideoAsync(); await SendJson(new { type = "video", state = "stopped" }, ct); }
                else await CloseAsync(ws, WebSocketCloseStatus.InvalidPayloadData, "Unknown command");
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally
        {
            cursorCts.Cancel();
            await StopVideoAsync();
            await StopAudioAsync();
            // Never leave a mouse button stuck down on the PC if the phone drops mid-press.
            if (_input != null) foreach (var b in held.ToList()) try { _input.Button(b, false); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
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
    // On Windows the re-imported key lives in the user's key store while serving; CertKeyCleanup removes it on shutdown and after a crash.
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
