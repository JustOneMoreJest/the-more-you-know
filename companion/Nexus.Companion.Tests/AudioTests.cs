using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Nexus.Companion;
using Xunit;

namespace Nexus.Companion.Tests;

public class AudioCommandTests
{
    static AudioCommand? P(string json) { using var d = JsonDocument.Parse(json); return AudioCommand.Parse(d.RootElement); }

    [Fact] public void Valid_commands_parse()
    {
        Assert.Equal("list", P("""{"type":"audio","action":"list"}""")!.Action);
        Assert.Equal("stop", P("""{"type":"audio","action":"stop"}""")!.Action);
        var s = P("""{"type":"audio","action":"start","device":"abc","pc":false}""")!;
        Assert.Equal(("start", "abc", false), (s.Action, s.DeviceId, s.PcOutput));
        Assert.Null(P("""{"type":"audio","action":"start","device":null,"pc":true}""")!.DeviceId);
    }

    [Theory]
    [InlineData("""{"type":"audio","action":"start"}""")]                              // the PC-speaker choice must be stated
    [InlineData("""{"type":"audio","action":"start","pc":"yes"}""")]
    [InlineData("""{"type":"audio","action":"start","pc":true,"device":5}""")]
    [InlineData("""{"type":"audio","action":"start","pc":true,"device":""}""")]
    [InlineData("""{"type":"audio","action":"start","pc":true,"device":"a\u0000b"}""")]
    [InlineData("""{"type":"audio","action":"mute"}""")]
    [InlineData("""{"type":"audio"}""")]
    public void Anything_else_is_rejected(string json) => Assert.Null(P(json));

    [Fact] public void Device_ids_are_length_limited() =>
        Assert.Null(P("{\"type\":\"audio\",\"action\":\"start\",\"pc\":true,\"device\":\"" + new string('x', 201) + "\"}"));
}

public class AudioServerTests : IAsyncLifetime
{
    sealed class FakeBackend : IAudioBackend
    {
        public readonly List<string> Calls = new();
        public volatile int Disposed;
        public IReadOnlyList<AudioDevice> List() => new[] { new AudioDevice("spk", "Speakers", "output", true), new AudioDevice("mic", "Mic", "input", false) };
        public IAudioSession Open(string? id, bool muteLocal)
        {
            if (id == "gone") throw new FileNotFoundException();
            lock (Calls) Calls.Add($"open {id ?? "default"} mute={muteLocal}");
            return new Session(this);
        }
        sealed class Session : IAudioSession
        {
            readonly FakeBackend _b;
            public Session(FakeBackend b) { _b = b; }
            public string DeviceName => "Fake";
            public async Task RunAsync(AudioFrameSender send, CancellationToken ct)
            {
                byte n = 0;
                while (true) { await send(new byte[] { AudioCommand.FrameMarker, n++, 0, 0, 0, 1, 2, 3 }, ct); await Task.Delay(10, ct); }
            }
            public void Dispose() => Interlocked.Increment(ref _b.Disposed);
        }
    }

    readonly string _dir = Path.Combine(Path.GetTempPath(), "nexus-audio-" + Guid.NewGuid().ToString("N"));
    readonly FakeBackend _backend = new();
    WebApplication _app = null!;
    Uri _uri = null!;
    string _secret = null!;

    public Task InitializeAsync() => StartAsync(_backend);

    async Task StartAsync(IAudioBackend? backend)
    {
        var store = new DeviceStore(Path.Combine(_dir, "devices.json"));
        var server = new CompanionServer(new CompanionConfig { BindAddress = "127.0.0.1" }, store, new PairingManager(store), new Log(_dir), null, null, backend);
        _app = server.Build(null, portOverride: 0);
        await _app.StartAsync();
        _uri = new Uri(CompanionServer.Addresses(_app).First().Replace("http://", "ws://") + "/ws");
        _secret = store.Add("Phone").Item2;
    }

    public async Task DisposeAsync() { await _app.StopAsync(); await _app.DisposeAsync(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static Task SendAsync(ClientWebSocket ws, object o) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o), WebSocketMessageType.Text, true, CancellationToken.None);

    async Task<ClientWebSocket> SignInAsync()
    {
        var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Origin", CompanionConfig.PagesOrigin);
        await ws.ConnectAsync(_uri, CancellationToken.None);
        await SendAsync(ws, new { type = "auth", secret = _secret });
        await NextAsync(ws); // ready
        return ws;
    }

    static async Task<(WebSocketMessageType Type, byte[] Data)> NextAsync(ClientWebSocket ws)
    {
        var buf = new byte[4096];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        return (r.MessageType, buf.AsSpan(0, r.Count).ToArray());
    }

    static async Task<string> NextTextAsync(ClientWebSocket ws)
    {
        while (true) { var (t, d) = await NextAsync(ws); if (t == WebSocketMessageType.Text) return Encoding.UTF8.GetString(d); }
    }

    static async Task WaitFor(Func<bool> cond) { for (int i = 0; i < 100 && !cond(); i++) await Task.Delay(50); Assert.True(cond()); }

    [Fact] public async Task Devices_can_be_listed()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "list" });
        var json = await NextTextAsync(ws);
        Assert.Contains("\"devices\"", json);
        Assert.Contains("Speakers", json);
        Assert.Contains("\"kind\":\"input\"", json);
    }

    [Fact] public async Task Starting_streams_marked_audio_frames_and_stopping_releases_the_session()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "start", device = "spk", pc = false });
        Assert.Contains("started", await NextTextAsync(ws));
        while (true) { var (t, d) = await NextAsync(ws); if (t == WebSocketMessageType.Binary) { Assert.Equal(AudioCommand.FrameMarker, d[0]); break; } }
        Assert.Equal("open spk mute=True", _backend.Calls[0]);
        await SendAsync(ws, new { type = "audio", action = "stop" });
        while (!(await NextTextAsync(ws)).Contains("stopped")) { }
        await WaitFor(() => _backend.Disposed == 1);
    }

    [Fact] public async Task The_session_is_released_when_the_phone_disconnects()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "start", pc = true });
        Assert.Contains("started", await NextTextAsync(ws));
        Assert.Equal("open default mute=False", _backend.Calls[0]);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        await WaitFor(() => _backend.Disposed == 1);
    }

    [Fact] public async Task Choosing_a_new_source_replaces_the_old_one()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "start", device = "spk", pc = true });
        Assert.Contains("started", await NextTextAsync(ws));
        await SendAsync(ws, new { type = "audio", action = "start", device = "mic", pc = true });
        while (!(await NextTextAsync(ws)).Contains("started")) { }
        Assert.Equal(1, _backend.Disposed);
    }

    [Fact] public async Task A_missing_device_is_reported()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "start", device = "gone", pc = true });
        Assert.Contains("DeviceNotFound", await NextTextAsync(ws));
    }

    [Fact] public async Task An_invalid_command_closes_the_connection()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "start" });
        WebSocketMessageType t;
        do { t = (await NextAsync(ws)).Type; } while (t != WebSocketMessageType.Close);
        Assert.Empty(_backend.Calls);
    }

    [Fact] public async Task Audio_is_refused_when_unavailable()
    {
        await _app.StopAsync();
        await StartAsync(null);
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "audio", action = "list" });
        Assert.Contains("AudioUnavailable", await NextTextAsync(ws));
    }
}
