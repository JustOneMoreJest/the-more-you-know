using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Nexus.Companion;
using Xunit;

namespace Nexus.Companion.Tests;

public class CaptureCursorTests
{
    [Theory]
    [InlineData(true, "0")]
    [InlineData(false, "1")]
    public void CaptureDrawsPointerOnlyWhenPhoneCannotDrawIt(bool allowInput, string expected)
    {
        var args = FfmpegVideoSource.BuildArgs(new CompanionConfig { AllowInput = allowInput });
        Assert.Equal(expected, args[args.IndexOf("-draw_mouse") + 1]);
    }
}

public class InputCommandTests
{
    static InputCommand? P(string json) { using var d = JsonDocument.Parse(json); return InputCommand.Parse(d.RootElement); }

    [Fact] public void Valid_commands_parse()
    {
        Assert.Equal((5, -7), (P("{\"kind\":\"move\",\"dx\":5,\"dy\":-7}")!.X, P("{\"kind\":\"move\",\"dx\":5,\"dy\":-7}")!.Y));
        var b = P("{\"kind\":\"button\",\"button\":\"right\",\"state\":\"down\"}")!;
        Assert.True(b.Down); Assert.Equal("right", b.Button);
        Assert.Equal(-3, P("{\"kind\":\"wheel\",\"notches\":-3}")!.Y);
        Assert.Equal("héllo 😀", P("{\"kind\":\"text\",\"text\":\"héllo 😀\"}")!.Value);
        var combo = P("{\"kind\":\"key\",\"key\":\"v\",\"mods\":[\"ctrl\",\"shift\"]}")!;
        Assert.Equal(new[] { "ctrl", "shift" }, combo.Mods); Assert.Equal("v", combo.Value);
        Assert.Equal("Space", P("{\"kind\":\"key\",\"key\":\"Space\",\"mods\":[\"ctrl\"]}")!.Value);
        Assert.Equal("Backspace", P("{\"kind\":\"key\",\"key\":\"Backspace\"}")!.Value);
    }

    [Theory]
    [InlineData("{\"kind\":\"move\",\"dx\":99999,\"dy\":0}")]
    [InlineData("{\"kind\":\"move\",\"dx\":1.5,\"dy\":0}")]
    [InlineData("{\"kind\":\"move\",\"dx\":\"1\",\"dy\":0}")]
    [InlineData("{\"kind\":\"move\",\"dx\":1}")]
    [InlineData("{\"kind\":\"button\",\"button\":\"back\",\"state\":\"down\"}")]
    [InlineData("{\"kind\":\"button\",\"button\":\"left\",\"state\":\"toggle\"}")]
    [InlineData("{\"kind\":\"wheel\",\"notches\":500}")]
    [InlineData("{\"kind\":\"keyboard\"}")]
    [InlineData("{\"kind\":\"text\",\"text\":\"\"}")]
    [InlineData("{\"kind\":\"text\",\"text\":\"a\\nb\"}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"F4\"}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"Control\"}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"c\"}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"cc\",\"mods\":[\"ctrl\"]}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"c\",\"mods\":[\"win\"]}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"c\",\"mods\":[\"ctrl\",\"ctrl\"]}")]
    [InlineData("{\"kind\":\"key\",\"key\":\"c\",\"mods\":\"ctrl\"}")]
    [InlineData("{}")]
    public void Bad_commands_are_rejected(string json) => Assert.Null(P(json));
}

public class LocalPriorityTests
{
    [Fact] public void Local_mouse_movement_pauses_the_phone_until_it_has_been_still()
    {
        long now = 0;
        var g = new LocalPriorityGate(() => now);
        Assert.True(g.AllowPhone(100, 100)); g.Moved(110, 100);
        now = 50; Assert.True(g.AllowPhone(110, 100)); g.Moved(120, 100);
        now = 100; Assert.False(g.AllowPhone(400, 300));            // the PC mouse moved the cursor
        now = 1000; Assert.False(g.AllowPhone(420, 310));           // still moving: hold extended
        now = 2000; Assert.False(g.AllowPhone(420, 310));           // still inside the hold
        now = 2600; Assert.True(g.AllowPhone(420, 310));            // quiet long enough
    }

    [Fact] public void Tiny_differences_do_not_count_as_local_movement()
    {
        var g = new LocalPriorityGate(() => 0);
        g.AllowPhone(0, 0); g.Moved(50, 50);
        Assert.True(g.AllowPhone(52, 49));
    }
}

public class InputServerTests : IAsyncLifetime
{
    sealed class Recorder : IInputInjector
    {
        public readonly List<string> Calls = new();
        public void MoveBy(int dx, int dy) { lock (Calls) Calls.Add($"move {dx},{dy}"); }
        public void Button(string b, bool d) { lock (Calls) Calls.Add($"{b} {(d ? "down" : "up")}"); }
        public void Wheel(int n) { lock (Calls) Calls.Add($"wheel {n}"); }
        public (int X, int Y)? CursorPosition() => (123, 45);
        public void Text(string t) { lock (Calls) Calls.Add($"text {t}"); }
        public void Key(string k, IReadOnlyList<string> m) { lock (Calls) Calls.Add($"key {string.Join("+", m.Append(k))}"); }
        public string[] Snapshot() { lock (Calls) return Calls.ToArray(); }
    }

    readonly string _dir = Path.Combine(Path.GetTempPath(), "nexus-input-" + Guid.NewGuid().ToString("N"));
    readonly Recorder _rec = new();
    DeviceStore _store = null!;
    WebApplication _app = null!;
    Uri _uri = null!;
    string _secret = null!;
    bool _withInput = true;

    public async Task InitializeAsync() => await StartAsync(true);

    async Task StartAsync(bool withInput)
    {
        if (_app != null) { await _app.StopAsync(); await _app.DisposeAsync(); }
        _withInput = withInput;
        _store = new DeviceStore(Path.Combine(_dir, "devices.json"));
        var server = new CompanionServer(new CompanionConfig { BindAddress = "127.0.0.1" }, _store, new PairingManager(_store), new Log(_dir), null, _withInput ? _rec : null);
        _app = server.Build(null, portOverride: 0);
        await _app.StartAsync();
        _uri = new Uri(CompanionServer.Addresses(_app).First().Replace("http://", "ws://") + "/ws");
        _secret = _store.Add("Phone").Item2;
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
        var buf = new byte[4096];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        Assert.Contains("ready", Encoding.UTF8.GetString(buf, 0, r.Count));
        return ws;
    }

    static async Task WaitFor(Func<bool> cond) { for (int i = 0; i < 100 && !cond(); i++) await Task.Delay(50); Assert.True(cond()); }

    [Fact] public async Task Input_reaches_the_injector_and_stuck_buttons_are_released_on_disconnect()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "input", kind = "move", dx = 10, dy = -4 });
        await SendAsync(ws, new { type = "input", kind = "button", button = "left", state = "down" });
        await SendAsync(ws, new { type = "input", kind = "text", text = "hi" });
        await SendAsync(ws, new { type = "input", kind = "key", key = "Enter" });
        await SendAsync(ws, new { type = "input", kind = "key", key = "c", mods = new[] { "ctrl" } });
        await WaitFor(() => _rec.Snapshot().Length >= 5);
        Assert.Equal(new[] { "move 10,-4", "left down", "text hi", "key Enter", "key ctrl+c" }, _rec.Snapshot());
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        await WaitFor(() => _rec.Snapshot().Length >= 6);
        Assert.Equal("left up", _rec.Snapshot()[5]);
    }

    [Fact] public async Task The_phone_is_told_where_the_pointer_is()
    {
        using var ws = await SignInAsync();
        var buf = new byte[1024];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(buf, 0, r.Count));
        Assert.Equal("cursor", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(123, doc.RootElement.GetProperty("x").GetInt32());
        Assert.Equal(45, doc.RootElement.GetProperty("y").GetInt32());
        Assert.Equal("arrow", doc.RootElement.GetProperty("shape").GetString());
        Assert.Equal(32, doc.RootElement.GetProperty("size").GetInt32());
    }

    [Fact] public async Task Invalid_input_closes_the_connection_without_touching_the_injector()
    {
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "input", kind = "move", dx = 999999, dy = 0 });
        var buf = new byte[1024];
        WebSocketReceiveResult r;
        do { r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token); } while (r.MessageType == WebSocketMessageType.Text); // skip cursor updates
        Assert.Equal(WebSocketMessageType.Close, r.MessageType);
        Assert.Empty(_rec.Snapshot());
    }

    [Fact] public async Task Input_is_refused_when_turned_off()
    {
        await StartAsync(false);
        using var ws = await SignInAsync();
        await SendAsync(ws, new { type = "input", kind = "wheel", notches = 1 });
        var buf = new byte[1024];
        var r = await ws.ReceiveAsync(buf, new CancellationTokenSource(5000).Token);
        Assert.Contains("unavailable", Encoding.UTF8.GetString(buf, 0, r.Count));
        Assert.Empty(_rec.Snapshot());
    }
}
