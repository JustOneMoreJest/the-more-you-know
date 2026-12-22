using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Nexus.Companion;
using Xunit;

public class ServerTests : IAsyncLifetime
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "nexus-srv-" + Guid.NewGuid().ToString("N"));
    DeviceStore _store = null!;
    PairingManager _pairing = null!;
    CompanionServer _server = null!;
    WebApplication _app = null!;
    Uri _uri = null!;

    public async Task InitializeAsync()
    {
        var config = new CompanionConfig { BindAddress = "127.0.0.1" };
        _store = new DeviceStore(Path.Combine(_dir, "devices.json"));
        _pairing = new PairingManager(_store);
        _server = new CompanionServer(config, _store, _pairing, new Log(_dir));
        _app = _server.Build(null, portOverride: 0);
        await _app.StartAsync();
        var http = CompanionServer.Addresses(_app).First();
        _uri = new Uri(http.Replace("http://", "ws://") + "/ws");
    }

    public async Task DisposeAsync() { await _app.StopAsync(); await _app.DisposeAsync(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    async Task<ClientWebSocket> ConnectAsync(string? origin = CompanionConfig.PagesOrigin)
    {
        var ws = new ClientWebSocket();
        if (origin != null) ws.Options.SetRequestHeader("Origin", origin);
        await ws.ConnectAsync(_uri, CancellationToken.None);
        return ws;
    }

    static Task SendAsync(ClientWebSocket ws, object o) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o), WebSocketMessageType.Text, true, CancellationToken.None);

    static async Task<JsonElement?> ReceiveJsonAsync(ClientWebSocket ws)
    {
        var buf = new byte[4096];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        if (r.MessageType == WebSocketMessageType.Close) return null;
        return JsonDocument.Parse(Encoding.UTF8.GetString(buf, 0, r.Count)).RootElement.Clone();
    }

    static async Task<WebSocketCloseStatus?> WaitCloseAsync(ClientWebSocket ws)
    {
        var buf = new byte[1024];
        var cts = new CancellationTokenSource(5000);
        while (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseSent)
        {
            var r = await ws.ReceiveAsync(buf, cts.Token);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                // Like a real browser, answer the close so the server can finish cleanly.
                if (ws.State == WebSocketState.CloseReceived) await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", cts.Token);
                return r.CloseStatus;
            }
        }
        return ws.CloseStatus;
    }

    [Fact] public async Task Wrong_origin_is_rejected()
    {
        await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync("https://evil.example"));
        await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(null));
    }

    [Fact] public async Task Pair_then_sign_in_with_the_secret()
    {
        var code = _pairing.Start();
        string secret;
        using (var ws = await ConnectAsync())
        {
            await SendAsync(ws, new { type = "pair", code, name = "Test phone" });
            var reply = (await ReceiveJsonAsync(ws))!.Value;
            Assert.Equal("paired", reply.GetProperty("type").GetString());
            secret = reply.GetProperty("secret").GetString()!;
        }
        await Task.Delay(200);
        using (var ws = await ConnectAsync())
        {
            await SendAsync(ws, new { type = "auth", secret });
            var reply = (await ReceiveJsonAsync(ws))!.Value;
            Assert.Equal("ready", reply.GetProperty("type").GetString());
            Assert.Equal("Test phone", reply.GetProperty("device").GetString());
        }
    }

    [Fact] public async Task Wrong_pairing_code_and_bad_secret_are_refused_and_closed()
    {
        _pairing.Start();
        using (var ws = await ConnectAsync())
        {
            await SendAsync(ws, new { type = "pair", code = "0000-0000", name = "x" });
            Assert.Equal("error", (await ReceiveJsonAsync(ws))!.Value.GetProperty("type").GetString());
            Assert.Equal(WebSocketCloseStatus.PolicyViolation, await WaitCloseAsync(ws));
        }
        await Task.Delay(200);
        using (var ws = await ConnectAsync())
        {
            await SendAsync(ws, new { type = "auth", secret = "nope" });
            Assert.Equal("error", (await ReceiveJsonAsync(ws))!.Value.GetProperty("type").GetString());
            Assert.Equal(WebSocketCloseStatus.PolicyViolation, await WaitCloseAsync(ws));
        }
        Assert.Empty(_store.List());
    }

    [Fact] public async Task Garbage_and_oversized_first_messages_are_closed()
    {
        using (var ws = await ConnectAsync())
        {
            await ws.SendAsync(Encoding.UTF8.GetBytes("not json"), WebSocketMessageType.Text, true, CancellationToken.None);
            Assert.Equal(WebSocketCloseStatus.InvalidPayloadData, await WaitCloseAsync(ws));
        }
        await Task.Delay(200);
        using (var ws = await ConnectAsync())
        {
            await ws.SendAsync(new byte[5000], WebSocketMessageType.Text, true, CancellationToken.None);
            Assert.Equal(WebSocketCloseStatus.InvalidPayloadData, await WaitCloseAsync(ws));
        }
    }

    [Fact] public async Task Only_one_phone_at_a_time_and_revoke_kicks_the_connected_device()
    {
        var (device, secret) = _store.Add("Phone");
        using var first = await ConnectAsync();
        await SendAsync(first, new { type = "auth", secret });
        Assert.Equal("ready", (await ReceiveJsonAsync(first))!.Value.GetProperty("type").GetString());

        await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync()); // 409

        Assert.True(_store.Revoke(device.Id));
        Assert.True(_server.DisconnectDevice(device.Id));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await WaitCloseAsync(first));
        await Task.Delay(200);
        Assert.False(_server.HasActiveSession);
    }

    [Fact] public async Task Emergency_disconnect_drops_the_active_session()
    {
        var (_, secret) = _store.Add("Phone");
        using var ws = await ConnectAsync();
        await SendAsync(ws, new { type = "auth", secret });
        await ReceiveJsonAsync(ws);
        Assert.True(_server.DisconnectActive());
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await WaitCloseAsync(ws));
        await Task.Delay(300);
        Assert.False(_server.DisconnectActive());
    }
}
