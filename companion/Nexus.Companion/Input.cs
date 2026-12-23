using System.Runtime.InteropServices;
using System.Text.Json;

namespace Nexus.Companion;

public interface IInputInjector
{
    // dx/dy are in video pixels; the injector scales them to the real screen.
    void MoveBy(int dx, int dy);
    void Button(string button, bool down);
    void Wheel(int notches);
    // Types text (any characters), and presses one allow-listed key (see InputCommand.Keys).
    void Text(string text);
    // Where the pointer is, in video pixels (null if unknown).
    (int X, int Y)? CursorPosition();
    // Which standard cursor is showing: arrow, ibeam, hand, wait, cross, resize-ew, resize-ns, resize-nwse, resize-nesw, move, no or hidden.
    string CursorShape() => "arrow";
    // The width of the Windows cursor image in video pixels (a 32 px cursor on a screen shown at half size is 16), so the phone can draw it at the same size.
    int CursorSize() => 32;
    // key is a name from InputCommand.Keys, or one letter/digit (only with modifiers, e.g. Ctrl+C). mods: ctrl, alt, shift.
    void Key(string key, IReadOnlyList<string> mods);
}

// A validated mouse command from the phone. Anything unexpected is rejected rather than guessed at.
public sealed class InputCommand
{
    public const int MaxMove = 2000, MaxWheel = 20, MaxText = 64;
    public static readonly string[] Modifiers = { "ctrl", "alt", "shift" };
    public static readonly string[] Keys = { "Backspace", "Enter", "Tab", "Space", "Escape", "Delete", "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Home", "End" };
    static readonly string[] Buttons = { "left", "right", "middle" };

    public string Kind { get; private set; } = "";
    public int X { get; private set; }
    public int Y { get; private set; }
    public string Button { get; private set; } = "";
    public string Value { get; private set; } = "";
    public string[] Mods { get; private set; } = Array.Empty<string>();
    public bool Down { get; private set; }

    public static InputCommand? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String) return null;
        switch (k.GetString())
        {
            case "move":
                if (!Int(root, "dx", MaxMove, out var dx) || !Int(root, "dy", MaxMove, out var dy)) return null;
                return new InputCommand { Kind = "move", X = dx, Y = dy };
            case "button":
                if (!root.TryGetProperty("button", out var b) || b.ValueKind != JsonValueKind.String || !Buttons.Contains(b.GetString())) return null;
                if (!root.TryGetProperty("state", out var s) || s.ValueKind != JsonValueKind.String || s.GetString() is not ("down" or "up")) return null;
                return new InputCommand { Kind = "button", Button = b.GetString()!, Down = s.GetString() == "down" };
            case "wheel":
                if (!Int(root, "notches", MaxWheel, out var n)) return null;
                return new InputCommand { Kind = "wheel", Y = n };
            case "text":
                if (!root.TryGetProperty("text", out var tx) || tx.ValueKind != JsonValueKind.String) return null;
                var text = tx.GetString()!;
                if (text.Length is 0 or > MaxText || text.Any(char.IsControl)) return null;
                return new InputCommand { Kind = "text", Value = text };
            case "key":
                if (!root.TryGetProperty("key", out var ke) || ke.ValueKind != JsonValueKind.String) return null;
                var mods = new List<string>();
                if (root.TryGetProperty("mods", out var m))
                {
                    if (m.ValueKind != JsonValueKind.Array || m.GetArrayLength() > Modifiers.Length) return null;
                    foreach (var item in m.EnumerateArray())
                    {
                        var name = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                        if (name == null || !Modifiers.Contains(name) || mods.Contains(name)) return null;
                        mods.Add(name);
                    }
                }
                var key = ke.GetString()!;
                // A bare letter or digit is only a shortcut key; ordinary typing goes through "text".
                bool shortcutKey = key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]) && mods.Count > 0;
                if (!shortcutKey && !Keys.Contains(key)) return null;
                return new InputCommand { Kind = "key", Value = key, Mods = mods.ToArray() };
            default: return null;
        }
    }

    static bool Int(JsonElement root, string name, int limit, out int value)
    {
        value = 0;
        if (!root.TryGetProperty(name, out var e) || e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out value)) return false;
        if (Math.Abs(value) > limit) { value = 0; return false; }
        return true;
    }

    // `held` tracks pressed buttons so the server can release them if the phone disconnects.
    public void Apply(IInputInjector injector, HashSet<string> held)
    {
        switch (Kind)
        {
            case "move": injector.MoveBy(X, Y); break;
            case "wheel": injector.Wheel(Y); break;
            case "text": injector.Text(Value); break;
            case "key": injector.Key(Value, Mods); break;
            case "button":
                if (Down) held.Add(Button); else held.Remove(Button);
                injector.Button(Button, Down);
                break;
        }
    }
}

// Local priority: if the cursor is somewhere other than where the phone last put it, someone is using the PC's own
// mouse. Phone movement and scrolling are then ignored until the PC mouse has been still for HoldMs.
public sealed class LocalPriorityGate
{
    public const int Slop = 3, HoldMs = 1500;
    readonly Func<long> _nowMs;
    (int X, int Y)? _expected;
    long _suspendedUntil;

    public LocalPriorityGate(Func<long>? nowMs = null) { _nowMs = nowMs ?? (() => Environment.TickCount64); }

    // Call before applying phone movement, with the cursor's current position. True means go ahead.
    public bool AllowPhone(int curX, int curY)
    {
        long now = _nowMs();
        if (_expected is { } e && (Math.Abs(curX - e.X) > Slop || Math.Abs(curY - e.Y) > Slop))
            _suspendedUntil = now + HoldMs;
        _expected = (curX, curY);
        return now >= _suspendedUntil;
    }

    // Call after the phone moved the cursor, with where it ended up.
    public void Moved(int x, int y) => _expected = (x, y);
}

// Windows-only. Uses SendInput for clicks and scrolling and SetCursorPos for movement, clamped to the whole desktop.
public sealed class WindowsInputInjector : IInputInjector
{
    const int SmXVirtual = 76, SmYVirtual = 77, SmCxVirtual = 78, SmCyVirtual = 79;
    const uint InputMouse = 0, InputKeyboard = 1, Wheel_ = 0x0800, KeyUp = 0x2, KeyUnicode = 0x4;
    const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, MiddleDown = 0x20, MiddleUp = 0x40;

    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int Dx, Dy; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    // The union is as large as its biggest member (the mouse record), so the size passed to SendInput stays correct.
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public InputUnion U; }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Point Pos; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);

    // Standard system cursors; with no module handle Windows returns shared handles, so they can be compared with the current one.
    static readonly Lazy<Dictionary<IntPtr, string>> StandardCursors = new(() =>
    {
        var map = new Dictionary<IntPtr, string>();
        foreach (var (id, name) in new[] { (32512, "arrow"), (32513, "ibeam"), (32514, "wait"), (32650, "wait"), (32515, "cross"), (32642, "resize-nwse"), (32643, "resize-nesw"),
                                           (32644, "resize-ew"), (32645, "resize-ns"), (32646, "move"), (32648, "no"), (32649, "hand") })
        {
            var h = LoadCursor(IntPtr.Zero, (IntPtr)id);
            if (h != IntPtr.Zero) map[h] = name;
        }
        return map;
    });

    const int SmCxCursor = 13;
    public int CursorSize()
    {
        int width = GetSystemMetrics(SmCxVirtual), cursor = GetSystemMetrics(SmCxCursor);
        return width > 0 && cursor > 0 ? (int)Math.Round((double)cursor * _videoWidth / width) : 32;
    }

    public string CursorShape()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref info)) return "arrow";
        if ((info.Flags & 1) == 0) return "hidden"; // CURSOR_SHOWING is not set
        return StandardCursors.Value.TryGetValue(info.Handle, out var name) ? name : "arrow"; // custom cursors fall back to the arrow
    }

    readonly int _videoWidth;
    readonly LocalPriorityGate _gate = new();

    public WindowsInputInjector(int videoWidth)
    {
        _videoWidth = Math.Max(1, videoWidth);
        SetProcessDPIAware(); // so cursor coordinates match the real screen pixels that the video captures
    }

    public void MoveBy(int dx, int dy)
    {
        int left = GetSystemMetrics(SmXVirtual), top = GetSystemMetrics(SmYVirtual);
        int width = GetSystemMetrics(SmCxVirtual), height = GetSystemMetrics(SmCyVirtual);
        if (width <= 0 || height <= 0 || !GetCursorPos(out var p)) throw new InvalidOperationException("Could not read the cursor position.");
        if (!_gate.AllowPhone(p.X, p.Y)) return;
        double scale = (double)width / _videoWidth;
        int x = Math.Clamp(p.X + (int)Math.Round(dx * scale), left, left + width - 1);
        int y = Math.Clamp(p.Y + (int)Math.Round(dy * scale), top, top + height - 1);
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("Could not move the cursor.");
        _gate.Moved(x, y);
    }

    public void Button(string button, bool down)
    {
        uint flag = (button, down) switch
        {
            ("left", true) => LeftDown, ("left", false) => LeftUp,
            ("right", true) => RightDown, ("right", false) => RightUp,
            ("middle", true) => MiddleDown, ("middle", false) => MiddleUp,
            _ => throw new InvalidOperationException("Unknown button."),
        };
        Send(flag, 0);
    }

    public void Wheel(int notches)
    {
        if (GetCursorPos(out var p) && !_gate.AllowPhone(p.X, p.Y)) return;
        Send(Wheel_, unchecked((uint)(notches * 120)));
    }

    static readonly Dictionary<string, ushort> VirtualKeys = new()
    {
        ["Backspace"] = 0x08, ["Space"] = 0x20, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Escape"] = 0x1B, ["End"] = 0x23, ["Home"] = 0x24,
        ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27, ["ArrowDown"] = 0x28, ["Delete"] = 0x2E,
    };

    const ushort VkControl = 0x11, VkMenu = 0x12, VkShift = 0x10;

    public (int X, int Y)? CursorPosition()
    {
        int left = GetSystemMetrics(SmXVirtual), top = GetSystemMetrics(SmYVirtual), width = GetSystemMetrics(SmCxVirtual);
        if (width <= 0 || !GetCursorPos(out var p)) return null;
        double scale = (double)_videoWidth / width;
        return ((int)Math.Round((p.X - left) * scale), (int)Math.Round((p.Y - top) * scale));
    }

    public void Key(string key, IReadOnlyList<string> mods)
    {
        ushort vk;
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0])) vk = char.ToUpperInvariant(key[0]); // VK codes for A-Z and 0-9 are their ASCII values
        else if (!VirtualKeys.TryGetValue(key, out vk)) throw new InvalidOperationException("Unknown key.");
        var modKeys = mods.Select(m => m switch { "ctrl" => VkControl, "alt" => VkMenu, "shift" => VkShift, _ => throw new InvalidOperationException("Unknown modifier.") }).ToList();
        var seq = new List<Input>();
        foreach (var mk in modKeys) seq.Add(Kb(mk, 0, 0));
        seq.Add(Kb(vk, 0, 0)); seq.Add(Kb(vk, 0, KeyUp));
        for (int i = modKeys.Count - 1; i >= 0; i--) seq.Add(Kb(modKeys[i], 0, KeyUp)); // modifiers always come back up in the same batch
        SendKeys(seq.ToArray());
    }

    // Unicode input types the character itself, so it works for any keyboard layout and symbol.
    public void Text(string text)
    {
        var list = new List<Input>();
        foreach (char c in text) { list.Add(Kb(0, c, KeyUnicode)); list.Add(Kb(0, c, KeyUnicode | KeyUp)); }
        SendKeys(list.ToArray());
    }

    static Input Kb(ushort vk, ushort scan, uint flags) =>
        new() { Type = InputKeyboard, U = new InputUnion { Key = new KeyInput { Vk = vk, Scan = scan, Flags = flags } } };

    static void SendKeys(Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new InvalidOperationException("Windows refused the keyboard input (a protected window may be in front).");
    }

    static void Send(uint flags, uint data)
    {
        var input = new[] { new Input { Type = InputMouse, U = new InputUnion { Mouse = new MouseInput { Flags = flags, Data = data } } } };
        if (SendInput(1, input, Marshal.SizeOf<Input>()) != 1) throw new InvalidOperationException("Windows refused the input (a protected window may be in front).");
    }
}
