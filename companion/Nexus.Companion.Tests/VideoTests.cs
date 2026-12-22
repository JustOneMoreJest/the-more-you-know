using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Nexus.Companion;
using Xunit;

public class SplitterTests
{
    static readonly byte[] Aud = { 0, 0, 0, 1, 0x09, 0xf0 };
    public static byte[] Unit(bool key, int payload = 10) =>
        Aud.Concat(key ? new byte[] { 0, 0, 1, 0x65 } : new byte[] { 0, 0, 1, 0x41 }).Concat(new byte[payload].Select(_ => (byte)7)).ToArray();

    [Fact] public void Splits_units_flags_keyframes_and_holds_back_the_newest()
    {
        var s = new AccessUnitSplitter();
        var all = Unit(true).Concat(Unit(false)).Concat(Unit(false)).ToArray();
        var units = s.Push(all);
        Assert.Equal(2, units.Count);
        Assert.Equal(1, units[0][0]);
        Assert.Equal(0, units[1][0]);
        Assert.Equal(Unit(true), units[0][1..]);
    }

    [Fact] public void Works_when_data_arrives_in_tiny_pieces()
    {
        var s = new AccessUnitSplitter();
        var all = Unit(true).Concat(Unit(false)).Concat(Unit(false)).ToArray();
        var units = new List<byte[]>();
        foreach (var b in all) units.AddRange(s.Push(new[] { b }));
        Assert.Equal(2, units.Count);
    }

    [Fact] public void Ignores_garbage_before_the_first_unit()
    {
        var s = new AccessUnitSplitter();
        var units = s.Push(new byte[] { 1, 2, 3 }.Concat(Unit(true)).Concat(Unit(false)).ToArray());
        Assert.Single(units);
        Assert.Equal(Unit(true), units[0][1..]);
    }
}

public class VideoServerTests : IAsyncLifetime
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "nexus-vid-" + Guid.NewGuid().ToString("N"));
    DeviceStore _store = null!;
    WebApplication _app = null!;
    Uri _uri = null!;
    string _secret = null!;
    Func<IVideoSource>? _factory;

    sealed class FakeSource : IVideoSource
    {
        readonly Stream _out;
        public bool Disposed;
        public FakeSource(Stream o) { _out = o; }
        public Stream Output => _out;
        public void Dispose() { Disposed = true; _out.Dispose(); }
    }

    // Never ends by itself: blocks until cancelled.
    sealed class EndlessStream : Stream
    {
        readonly byte[] _head; int _pos;
        public EndlessStream(byte[] head) { _head = head; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pos < _head.Length) { var n = Math.Min(buffer.Length, _head.Length - _pos); _head.AsMemory(_pos, n).CopyTo(buffer); _pos += n; return n; }
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin r) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    public async Task InitializeAsync()
    {
        var config = new CompanionConfig { BindAddress = "127.0.0.1" };
        _store = new DeviceStore(Path.Combine(_dir, "devices.json"));
        var server = new CompanionServer(config, _store, new PairingManager(_store), new Log(_dir), () => _factory!());
        _app = server.Build(null, portOverride: 0);
        await _app.StartAsync();
        _uri = new Uri(CompanionServer.Addresses(_app).First().Replace("http://", "ws://") + "/ws");
        _secret = _store.Add("Phone").Item2;
    }

    public async Task DisposeAsync() { await _app.StopAsync(); await _app.DisposeAsync(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    async Task<ClientWebSocket> SignInAsync()
    {
        var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Origin", CompanionConfig.PagesOrigin);
        await ws.ConnectAsync(_uri, CancellationToken.None);
        await SendAsync(ws, new { type = "auth", secret = _secret });
        Assert.Equal("ready", (await ReceiveAsync(ws)).json!.Value.GetProperty("type").GetString());
        return ws;
    }

    static Task SendAsync(ClientWebSocket ws, object o) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o), WebSocketMessageType.Text, true, CancellationToken.None);

    static async Task<(JsonElement? json, byte[]? binary)> ReceiveAsync(ClientWebSocket ws)
    {
        var buf = new byte[64 * 1024];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        if (r.MessageType == WebSocketMessageType.Binary) return (null, buf[..r.Count]);
        if (r.MessageType == WebSocketMessageType.Close) return (null, null);
        return (JsonDocument.Parse(Encoding.UTF8.GetString(buf, 0, r.Count)).RootElement.Clone(), null);
    }

    static string? State(JsonElement? j) => j?.GetProperty("state").GetString();

    [Fact] public async Task Video_start_sends_frames_then_reports_when_the_encoder_ends()
    {
        var data = SplitterTests.Unit(true).Concat(SplitterTests.Unit(false)).Concat(SplitterTests.Unit(false)).ToArray();
        _factory = () => new FakeSource(new MemoryStream(data));
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "video", action = "start" });
        Assert.Equal("started", State((await ReceiveAsync(ws)).json));
        var f1 = (await ReceiveAsync(ws)).binary!; var f2 = (await ReceiveAsync(ws)).binary!;
        Assert.Equal(1, f1[0]); Assert.Equal(0, f2[0]);
        var end = (await ReceiveAsync(ws)).json!.Value;
        Assert.Equal("error", State(end)); Assert.Equal("VideoEnded", end.GetProperty("reason").GetString());
    }

    [Fact] public async Task Video_stop_stops_the_encoder_and_can_restart()
    {
        var sources = new List<FakeSource>();
        _factory = () => { var s = new FakeSource(new EndlessStream(SplitterTests.Unit(true).Concat(SplitterTests.Unit(false)).ToArray())); sources.Add(s); return s; };
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "video", action = "start" });
        Assert.Equal("started", State((await ReceiveAsync(ws)).json));
        Assert.Equal(1, (await ReceiveAsync(ws)).binary![0]);
        await SendAsync(ws, new { type = "video", action = "stop" });
        JsonElement? reply; do { reply = (await ReceiveAsync(ws)).json; } while (reply == null);
        Assert.Equal("stopped", State(reply));
        Assert.True(sources[0].Disposed);
        await SendAsync(ws, new { type = "video", action = "start" });
        do { reply = (await ReceiveAsync(ws)).json; } while (reply == null);
        Assert.Equal("started", State(reply));
        Assert.Equal(2, sources.Count);
    }

    [Fact] public async Task Video_is_refused_when_unavailable_and_unknown_commands_close_the_connection()
    {
        _factory = null;
        // A null factory inside the lambda would throw, so exercise the "unavailable" path with a server that has none.
        var dir = _dir + "-n";
        var store = new DeviceStore(Path.Combine(dir, "devices.json"));
        var secret = store.Add("P").Item2;
        var server = new CompanionServer(new CompanionConfig { BindAddress = "127.0.0.1" }, store, new PairingManager(store), new Log(dir));
        var app = server.Build(null, portOverride: 0);
        await app.StartAsync();
        try
        {
            var uri = new Uri(CompanionServer.Addresses(app).First().Replace("http://", "ws://") + "/ws");
            using var ws = new ClientWebSocket();
            ws.Options.SetRequestHeader("Origin", CompanionConfig.PagesOrigin);
            await ws.ConnectAsync(uri, CancellationToken.None);
            await SendAsync(ws, new { type = "auth", secret });
            await ReceiveAsync(ws);
            await SendAsync(ws, new { type = "video", action = "start" });
            var reply = (await ReceiveAsync(ws)).json!.Value;
            Assert.Equal("VideoUnavailable", reply.GetProperty("reason").GetString());
            await SendAsync(ws, new { type = "mouse", x = 1 });
            var buf = new byte[256];
            var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
            Assert.Equal(WebSocketMessageType.Close, r.MessageType);
            Assert.Equal(WebSocketCloseStatus.InvalidPayloadData, r.CloseStatus);
        }
        finally { await app.StopAsync(); await app.DisposeAsync(); if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
