using System.Runtime.InteropServices;

namespace SunriseAlarm;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size; public uint Time; }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte key, byte scan, uint flags, nint extra);

    /// <summary>Presses Windows + Ctrl + C, the color filter shortcut.</summary>
    public static void PressColorFilterShortcut() => Press(0x5B, 0x11, 0x43);

    public static void Press(params byte[] keys)
    {
        foreach (var k in keys) keybd_event(k, 0, 0, 0);
        foreach (var k in keys.Reverse()) keybd_event(k, 0, 2, 0);
    }

    public const nint TopMost = -1;
    public const uint NoActivate = 0x10;

    /// <summary>Keeps the PC and its display on. Must be called from the same thread each time.</summary>
    public static void KeepAwake(bool on)
    {
        const uint continuous = 0x80000000, system = 1, display = 2;
        SetThreadExecutionState(on ? continuous | system | display : continuous);
    }

    /// <summary>Milliseconds since the last key, click, touch or mouse move anywhere.</summary>
    public static long IdleMs()
    {
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) : long.MaxValue;
    }
}
