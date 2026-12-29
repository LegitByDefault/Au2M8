using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Au2M8;

public sealed class MouseRecorder
{
    private const int WhKeyboardLl = 13, WhMouseLl = 14;
    private const int WmMouseMove = 0x0200, WmLButtonDown = 0x0201, WmLButtonUp = 0x0202,
        WmRButtonDown = 0x0204, WmRButtonUp = 0x0205, WmMButtonDown = 0x0207,
        WmMButtonUp = 0x0208, WmMouseWheel = 0x020A;
    private const int WmKeyDown = 0x0100, WmKeyUp = 0x0101, WmSysKeyDown = 0x0104, WmSysKeyUp = 0x0105;
    private nint _mouseHook, _keyboardHook;
    private Native.LowLevelMouseProc? _mouseCallback;
    private Native.LowLevelKeyboardProc? _keyboardCallback;
    private readonly Stopwatch _clock = new();
    private long _lastMoveMs;
    private bool _leftHeld, _rightHeld, _middleHeld;
    public List<MouseEventData> Events { get; private set; } = new();
    public List<string> TargetProcessNames { get; private set; } = new();
    public event EventHandler? EventAdded;

    public void Start(bool captureKeyboard = false)
    {
        Stop();
        Events = new();
        TargetProcessNames = new();
        _lastMoveMs = 0;
        _leftHeld = _rightHeld = _middleHeld = false;
        _clock.Restart();
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        var moduleHandle = Native.GetModuleHandle(module.ModuleName);
        _mouseCallback = MouseHookCallback;
        _mouseHook = Native.SetWindowsHookEx(WhMouseLl, _mouseCallback, moduleHandle, 0);
        if (_mouseHook == 0)
        {
            Stop();
            throw new InvalidOperationException("Windows could not start the mouse recording hook.");
        }
        if (captureKeyboard)
        {
            _keyboardCallback = KeyboardHookCallback;
            _keyboardHook = Native.SetWindowsHookEx(WhKeyboardLl, _keyboardCallback, moduleHandle, 0);
            if (_keyboardHook == 0)
            {
                Stop();
                throw new InvalidOperationException("Windows could not start the keyboard recording hook.");
            }
        }
    }

    public void Stop()
    {
        if (_mouseHook != 0) Native.UnhookWindowsHookEx(_mouseHook);
        if (_keyboardHook != 0) Native.UnhookWindowsHookEx(_keyboardHook);
        _mouseHook = 0;
        _keyboardHook = 0;
        _mouseCallback = null;
        _keyboardCallback = null;
        _clock.Stop();
    }

    private bool IsOurForegroundWindow()
    {
        var hwnd = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(hwnd, out var processId);
        return processId == (uint)Environment.ProcessId;
    }

    private void TrackTargetProcess(nint hwnd)
    {
        if (hwnd == 0) return;
        Native.GetWindowThreadProcessId(hwnd, out var processId);
        if (processId == 0 || processId == (uint)Environment.ProcessId) return;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (!TargetProcessNames.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase))
                TargetProcessNames.Add(process.ProcessName);
        }
        catch (ArgumentException) { /* The target may have exited during the hook callback. */ }
        catch (InvalidOperationException) { /* Ignore processes that exit while being inspected. */ }
    }

    private void AddEvent(MouseEventData item)
    {
        var elapsed = _clock.ElapsedMilliseconds;
        item.AtMs = elapsed;
        item.DelayMs = Events.Count == 0 ? 0 : Math.Max(0, elapsed - Events[^1].AtMs);
        Events.Add(item);
        EventAdded?.Invoke(this, EventArgs.Empty);
    }

    private nint MouseHookCallback(int code, nint wParam, nint lParam)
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
                var isOurTarget = targetProcessId == (uint)Environment.ProcessId;
                var elapsed = _clock.ElapsedMilliseconds;
                var isButtonUp = msg is WmLButtonUp or WmRButtonUp or WmMButtonUp;
                var isActiveDrag = _leftHeld || _rightHeld || _middleHeld;
                // Once a drag starts in another app, keep recording its movement and release
                // even when the pointer crosses Au2M8 or another window boundary.
                var shouldRecord = !isOurTarget || (isActiveDrag && (msg == WmMouseMove || isButtonUp));
                if (shouldRecord && (msg != WmMouseMove || elapsed - _lastMoveMs >= 18))
                {
                    if (!isOurTarget) TrackTargetProcess(target);
                    if (msg == WmMouseMove) _lastMoveMs = elapsed;
                    var kind = msg switch
                    {
                        WmMouseMove => "Move",
                        WmLButtonDown => "LeftDown", WmLButtonUp => "LeftUp",
                        WmRButtonDown => "RightDown", WmRButtonUp => "RightUp",
                        WmMButtonDown => "MiddleDown", WmMButtonUp => "MiddleUp",
                        WmMouseWheel => "Wheel", _ => "Unknown"
                    };
                    AddEvent(new MouseEventData
                    {
                        X = data.pt.x, Y = data.pt.y, Kind = kind,
                        WheelDelta = msg == WmMouseWheel ? unchecked((short)(data.mouseData >> 16)) : 0
                    });
                    if (msg == WmLButtonDown) _leftHeld = true;
                    else if (msg == WmLButtonUp) _leftHeld = false;
                    else if (msg == WmRButtonDown) _rightHeld = true;
                    else if (msg == WmRButtonUp) _rightHeld = false;
                    else if (msg == WmMButtonDown) _middleHeld = true;
                    else if (msg == WmMButtonUp) _middleHeld = false;
                }
            }
        }
        return Native.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    private nint KeyboardHookCallback(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && !IsOurForegroundWindow())
        {
            var msg = wParam.ToInt32();
            if (msg is WmKeyDown or WmKeyUp or WmSysKeyDown or WmSysKeyUp)
            {
                TrackTargetProcess(Native.GetForegroundWindow());
                var key = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                // F12 is reserved as the emergency stop and is deliberately not recorded.
                if (key.vkCode != 0x7B)
                    AddEvent(new MouseEventData
                    {
                        Kind = msg is WmKeyDown or WmSysKeyDown ? "KeyDown" : "KeyUp",
                        KeyCode = (int)key.vkCode,
                        ScanCode = (int)key.scanCode,
                        KeyExtended = (key.flags & 0x01) != 0
                    });
            }
        }
        return Native.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    public static async Task PlayAsync(IReadOnlyList<MouseEventData> events, Func<bool> keepGoing, CancellationToken cancellationToken = default)
    {
        var heldKeys = new Dictionary<int, MouseEventData>();
        var heldMouse = new HashSet<string>();
        try
        {
            foreach (var e in events)
            {
                if (!keepGoing() || cancellationToken.IsCancellationRequested) break;
                await Task.Delay((int)Math.Clamp(e.DelayMs, 0, 300000), cancellationToken);
                if (!keepGoing() || cancellationToken.IsCancellationRequested) break;

                if (e.Kind is "KeyDown" or "KeyUp")
                {
                    SendKey(e, e.Kind == "KeyUp");
                    if (e.Kind == "KeyDown") heldKeys[e.KeyCode] = e;
                    else heldKeys.Remove(e.KeyCode);
                    continue;
                }

                if (!Native.SetCursorPos(e.X, e.Y))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Windows could not move the pointer to ({e.X}, {e.Y}).");
                uint flag = e.Kind switch
                {
                    "LeftDown" => Native.MouseEventFLeftDown, "LeftUp" => Native.MouseEventFLeftUp,
                    "RightDown" => Native.MouseEventFRightDown, "RightUp" => Native.MouseEventFRightUp,
                    "MiddleDown" => Native.MouseEventFMiddleDown, "MiddleUp" => Native.MouseEventFMiddleUp,
                    "Wheel" => Native.MouseEventFWheel, _ => 0
                };
                if (flag != 0)
                {
                    SendMouse(flag, e.WheelDelta);
                    if (e.Kind.EndsWith("Down", StringComparison.Ordinal)) heldMouse.Add(e.Kind[..^4]);
                    if (e.Kind.EndsWith("Up", StringComparison.Ordinal)) heldMouse.Remove(e.Kind[..^2]);
                }
            }
        }
        finally
        {
            // Never leave a key or mouse button held if F12 or cancellation interrupts playback.
            foreach (var key in heldKeys.Values)
            {
                try { SendKey(key, true); } catch { /* Best-effort release during cancellation or failure. */ }
            }
            foreach (var button in heldMouse)
            {
                uint up = button switch
                {
                    "Left" => Native.MouseEventFLeftUp,
                    "Right" => Native.MouseEventFRightUp,
                    "Middle" => Native.MouseEventFMiddleUp,
                    _ => 0
                };
                if (up != 0)
                {
                    try { SendMouse(up, 0); } catch { /* Best-effort release during cancellation or failure. */ }
                }
            }
        }
    }

    private static void SendKey(MouseEventData e, bool keyUp)
    {
        var input = new Native.INPUT
        {
            type = Native.InputKeyboard,
            U = new Native.InputUnion
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = (ushort)e.KeyCode,
                    wScan = (ushort)e.ScanCode,
                    dwFlags = (keyUp ? Native.KeyEventFKeyUp : 0) |
                              (e.KeyExtended ? Native.KeyEventFExtendedKey : 0)
                }
            }
        };
        if (Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>()) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows rejected a simulated keyboard input event.");
    }

    private static void SendMouse(uint flag, int wheelDelta)
    {
        var input = new Native.INPUT
        {
            type = Native.InputMouse,
            U = new Native.InputUnion
            {
                mi = new Native.MOUSEINPUT
                {
                    dwFlags = flag,
                    mouseData = flag == Native.MouseEventFWheel ? unchecked((uint)wheelDelta) : 0
                }
            }
        };
        if (Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>()) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows rejected a simulated mouse input event.");
    }
}

public sealed class MouseEventData
{
    public int X { get; set; }
    public int Y { get; set; }
    public string Kind { get; set; } = "Move";
    public int WheelDelta { get; set; }
    public int KeyCode { get; set; }
    public int ScanCode { get; set; }
    public bool KeyExtended { get; set; }
    public long AtMs { get; set; }
    public long DelayMs { get; set; }
}

internal static class Native
{
    public delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);
    public delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT
    {
        public POINT pt; public uint mouseData, flags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT
    {
        public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT
    {
        public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo;
    }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT
    {
        public uint type; public InputUnion U;
    }
    public const uint InputMouse = 0, InputKeyboard = 1, KeyEventFKeyUp = 0x0002,
        KeyEventFExtendedKey = 0x0001, MouseEventFLeftDown = 0x0002, MouseEventFLeftUp = 0x0004,
        MouseEventFRightDown = 0x0008, MouseEventFRightUp = 0x0010, MouseEventFMiddleDown = 0x0020,
        MouseEventFMiddleUp = 0x0040, MouseEventFWheel = 0x0800;
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc callback, nint hMod, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, nint hMod, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] public static extern nint GetModuleHandle(string? moduleName);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(POINT point);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint SendMessageTimeout(nint hwnd, uint msg, nint wParam, string lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnregisterHotKey(nint hwnd, int id);
}
