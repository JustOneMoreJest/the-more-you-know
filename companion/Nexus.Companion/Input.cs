using System.Runtime.InteropServices;
using System.Text.Json;

namespace Nexus.Companion;

public interface IInputInjector
{
    // dx/dy are in video pixels; the injector scales them to the real screen.
    void MoveBy(int dx, int dy);
    void Button(string button, bool down);
    void Wheel(int notches);
}

// A validated mouse command from the phone. Anything unexpected is rejected rather than guessed at.
public sealed class InputCommand
{
    public const int MaxMove = 2000, MaxWheel = 20;
    static readonly string[] Buttons = { "left", "right", "middle" };

    public string Kind { get; private set; } = "";
    public int X { get; private set; }
    public int Y { get; private set; }
    public string Button { get; private set; } = "";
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
            case "button":
                if (Down) held.Add(Button); else held.Remove(Button);
                injector.Button(Button, Down);
                break;
        }
    }
}

// Windows-only. Uses SendInput for clicks and scrolling and SetCursorPos for movement, clamped to the whole desktop.
public sealed class WindowsInputInjector : IInputInjector
{
    const int SmXVirtual = 76, SmYVirtual = 77, SmCxVirtual = 78, SmCyVirtual = 79;
    const uint InputMouse = 0, Wheel_ = 0x0800;
    const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, MiddleDown = 0x20, MiddleUp = 0x40;

    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int Dx, Dy; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public MouseInput Mouse; }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    readonly int _videoWidth;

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
        double scale = (double)width / _videoWidth;
        int x = Math.Clamp(p.X + (int)Math.Round(dx * scale), left, left + width - 1);
        int y = Math.Clamp(p.Y + (int)Math.Round(dy * scale), top, top + height - 1);
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("Could not move the cursor.");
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

    public void Wheel(int notches) => Send(Wheel_, unchecked((uint)(notches * 120)));

    static void Send(uint flags, uint data)
    {
        var input = new[] { new Input { Type = InputMouse, Mouse = new MouseInput { Flags = flags, Data = data } } };
        if (SendInput(1, input, Marshal.SizeOf<Input>()) != 1) throw new InvalidOperationException("Windows refused the input (a protected window may be in front).");
    }
}
