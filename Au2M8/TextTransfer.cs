using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Au2M8;

/// <summary>Types recognized text directly into a previously selected window without using the clipboard.</summary>
public static class TextTransfer
{
    public static void SendText(nint targetWindow, uint expectedProcessId, string text)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("There is no text to transfer.", nameof(text));
        if (targetWindow == 0 || !IsWindow(targetWindow))
            throw new InvalidOperationException("The selected destination window is no longer available.");

        GetWindowThreadProcessId(targetWindow, out var actualProcessId);
        if (actualProcessId == 0 || actualProcessId != expectedProcessId)
            throw new InvalidOperationException("The destination application changed or closed. Select it again.");

        if (!SetForegroundWindow(targetWindow))
            throw new InvalidOperationException("Windows did not allow Au2M8 to activate the destination. Click its input field and try again.");

        Thread.Sleep(250);
        if (GetForegroundWindow() != targetWindow)
            throw new InvalidOperationException("The destination did not receive focus. Click its intended text field and try again.");

        foreach (var character in text)
        {
            SendUnicode(character, keyUp: false);
            SendUnicode(character, keyUp: true);
        }
    }

    private static void SendUnicode(char character, bool keyUp)
    {
        var input = new Native.INPUT
        {
            type = Native.InputKeyboard,
            U = new Native.InputUnion
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = character,
                    dwFlags = 0x0004u | (keyUp ? Native.KeyEventFKeyUp : 0u)
                }
            }
        };
        if (Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>()) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows rejected a text-transfer input event.");
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
}
