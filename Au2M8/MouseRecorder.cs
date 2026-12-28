using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Au2M8;

public sealed class MouseRecorder
{
    private const int WhMouseLl = 14;
    private const int WmMouseMove = 0x0200, WmLButtonDown = 0x0201, WmLButtonUp = 0x0202,
        WmRButtonDown = 0x0204, WmRButtonUp = 0x0205, WmMButtonDown = 0x0207,
        WmMButtonUp = 0x0208, WmMouseWheel = 0x020A;
    private nint _hook;
    private Native.LowLevelMouseProc? _callback;
    private readonly Stopwatch _clock = new();
    private long _lastMoveMs;
    public List<MouseEventData> Events { get; private set; } = new();
    public event EventHandler? EventAdded;

    public void Start()
    {
        Stop();
        Events = new();
        _clock.Restart();
        _callback = HookCallback;
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = Native.SetWindowsHookEx(WhMouseLl, _callback,
            Native.GetModuleHandle(module.ModuleName), 0);
        if (_hook == 0) throw new InvalidOperationException("Windows could not start the mouse recording hook.");
    }

    public void Stop()
    {
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
        _hook = 0;
        _callback = null;
        _clock.Stop();
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code >= 0)
        {
            var msg = wParam.ToInt32();
            if (msg is WmMouseMove or WmLButtonDown or WmLButtonUp or WmRButtonDown or WmRButtonUp
                or WmMButtonDown or WmMButtonUp or WmMouseWheel)
            {
                var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                var target = Native.WindowFromPoint(data.pt);
                Native.GetWindowThreadProcessId(target, out var targetProcessId);
                if (targetProcessId == (uint)Environment.ProcessId)
                    return Native.CallNextHookEx(_hook, code, wParam, lParam);
                var elapsed = _clock.ElapsedMilliseconds;
                if (msg != WmMouseMove || elapsed - _lastMoveMs >= 18)
                {
                    if (msg == WmMouseMove) _lastMoveMs = elapsed;
                    var kind = msg switch
                    {
                        WmMouseMove => "Move",
                        WmLButtonDown => "LeftDown", WmLButtonUp => "LeftUp",
                        WmRButtonDown => "RightDown", WmRButtonUp => "RightUp",
                        WmMButtonDown => "MiddleDown", WmMButtonUp => "MiddleUp",
                        WmMouseWheel => "Wheel", _ => "Unknown"
                    };
                    Events.Add(new MouseEventData
                    {
                        X = data.pt.x, Y = data.pt.y, Kind = kind,
                        WheelDelta = msg == WmMouseWheel ? unchecked((short)(data.mouseData >> 16)) : 0,
                        DelayMs = Events.Count == 0 ? 0 : Math.Max(0, elapsed - Events[^1].AtMs),
                        AtMs = elapsed
                    });
                    EventAdded?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }

    public static async Task PlayAsync(IReadOnlyList<MouseEventData> events, Func<bool> keepGoing)
    {
        foreach (var e in events)
        {
            if (!keepGoing()) break;
            await Task.Delay((int)Math.Clamp(e.DelayMs, 0, 5000));
            if (!keepGoing()) break;
            Native.SetCursorPos(e.X, e.Y);
            uint flag = e.Kind switch
            {
                "LeftDown" => Native.MouseEventFLeftDown, "LeftUp" => Native.MouseEventFLeftUp,
                "RightDown" => Native.MouseEventFRightDown, "RightUp" => Native.MouseEventFRightUp,
                "MiddleDown" => Native.MouseEventFMiddleDown, "MiddleUp" => Native.MouseEventFMiddleUp,
                "Wheel" => Native.MouseEventFWheel, _ => 0
            };
            if (flag != 0)
            {
                var input = new Native.INPUT
                {
                    type = Native.InputMouse,
                    U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flag, mouseData = unchecked((uint)e.WheelDelta) } }
                };
                Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>());
            }
        }
    }
}

public sealed class MouseEventData
{
    public int X { get; set; }
    public int Y { get; set; }
    public string Kind { get; set; } = "Move";
    public int WheelDelta { get; set; }
    public long AtMs { get; set; }
    public long DelayMs { get; set; }
}

internal static class Native
{
    public delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT
    {
        public POINT pt; public uint mouseData, flags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT
    {
        public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
    }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT
    {
        public uint type; public InputUnion U;
    }
    public const uint InputMouse = 0, MouseEventFLeftDown = 0x0002, MouseEventFLeftUp = 0x0004,
        MouseEventFRightDown = 0x0008, MouseEventFRightUp = 0x0010, MouseEventFMiddleDown = 0x0020,
        MouseEventFMiddleUp = 0x0040, MouseEventFWheel = 0x0800;
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc callback, nint hMod, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] public static extern nint GetModuleHandle(string? moduleName);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(POINT point);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnregisterHotKey(nint hwnd, int id);
}
