using System.Runtime.InteropServices;

namespace Nexus.Companion;

// Windows-only global hotkey (Ctrl+Alt+Shift+D) that runs an action from any window, e.g. to drop the phone.
public sealed class EmergencyHotkey : IDisposable
{
    const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModNoRepeat = 0x4000;
    const uint VkD = 0x44;
    const uint WmHotkey = 0x0312, WmQuit = 0x0012;
    const int HotkeyId = 1;

    public const string Description = "Ctrl+Alt+Shift+D";

    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public IntPtr Hwnd; public uint Message; public UIntPtr WParam; public IntPtr LParam; public uint Time; public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern int GetMessage(out Msg msg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint threadId, uint msg, UIntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    readonly Thread thread;
    uint threadId;

    EmergencyHotkey(Action onPressed, ManualResetEventSlim started, Action<string> warn)
    {
        thread = new Thread(() =>
        {
            threadId = GetCurrentThreadId();
            var ok = RegisterHotKey(IntPtr.Zero, HotkeyId, ModControl | ModAlt | ModShift | ModNoRepeat, VkD);
            if (!ok) { Registered = false; warn($"Could not register {Description} (error {Marshal.GetLastWin32Error()}); another program may be using it."); started.Set(); return; }
            Registered = true;
            started.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
                if (msg.Message == WmHotkey && (int)msg.WParam == HotkeyId)
                {
                    try { onPressed(); } catch (Exception e) { warn($"Hotkey action failed: {e.Message}"); }
                }
            UnregisterHotKey(IntPtr.Zero, HotkeyId);
        }) { IsBackground = true, Name = "EmergencyHotkey" };
    }

    public bool Registered { get; private set; }

    // Returns null on non-Windows systems or if the hotkey could not be registered.
    public static EmergencyHotkey? TryStart(Action onPressed, Action<string> warn)
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var started = new ManualResetEventSlim();
        var hk = new EmergencyHotkey(onPressed, started, warn);
        hk.thread.Start();
        started.Wait(TimeSpan.FromSeconds(5));
        if (hk.Registered) return hk;
        hk.Dispose();
        return null;
    }

    public void Dispose()
    {
        if (threadId != 0) PostThreadMessage(threadId, WmQuit, UIntPtr.Zero, IntPtr.Zero);
    }
}
