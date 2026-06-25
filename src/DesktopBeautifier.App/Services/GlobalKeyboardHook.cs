using System.Runtime.InteropServices;
using System.Windows.Input;

namespace DesktopBeautifier.Services;

public sealed class GlobalKeyboardHook : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;

    private readonly HookProc _hookProc;
    private readonly Func<Key, ModifierKeys, bool> _onKeyDown;
    private IntPtr _hook;

    private GlobalKeyboardHook(Func<Key, ModifierKeys, bool> onKeyDown)
    {
        _onKeyDown = onKeyDown;
        _hookProc = OnHook;
        _hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(null), 0);
    }

    public static GlobalKeyboardHook Start(Func<Key, ModifierKeys, bool> onKeyDown)
    {
        return new GlobalKeyboardHook(onKeyDown);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
        {
            return;
        }

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && IsKeyDownMessage(wParam.ToInt32()))
        {
            var info = Marshal.PtrToStructure<KeyboardHookStruct>(lParam);
            var key = KeyInterop.KeyFromVirtualKey(info.VirtualKeyCode);
            var modifiers = GetModifiers();
            if (!ShouldForwardToUi(key, modifiers))
            {
                return CallNextHookEx(_hook, code, wParam, lParam);
            }

            if (_onKeyDown(key, modifiers))
            {
                return new IntPtr(1);
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool IsKeyDownMessage(int message)
    {
        return message is WmKeyDown or WmSysKeyDown;
    }

    public static bool ShouldForwardToUi(Key key, ModifierKeys modifiers)
    {
        return DesktopKeyboardShortcuts.FromKey(key, modifiers) != DesktopKeyboardCommand.None;
    }

    private static ModifierKeys GetModifiers()
    {
        var modifiers = ModifierKeys.None;
        if (IsKeyPressed(Key.LeftCtrl) || IsKeyPressed(Key.RightCtrl))
        {
            modifiers |= ModifierKeys.Control;
        }

        if (IsKeyPressed(Key.LeftShift) || IsKeyPressed(Key.RightShift))
        {
            modifiers |= ModifierKeys.Shift;
        }

        if (IsKeyPressed(Key.LeftAlt) || IsKeyPressed(Key.RightAlt))
        {
            modifiers |= ModifierKeys.Alt;
        }

        if (IsKeyPressed(Key.LWin) || IsKeyPressed(Key.RWin))
        {
            modifiers |= ModifierKeys.Windows;
        }

        return modifiers;
    }

    private static bool IsKeyPressed(Key key)
    {
        return (GetKeyState(KeyInterop.VirtualKeyFromKey(key)) & 0x8000) != 0;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct KeyboardHookStruct
    {
        public readonly int VirtualKeyCode;
        public readonly int ScanCode;
        public readonly int Flags;
        public readonly int Time;
        public readonly IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(
        int hookId,
        HookProc callback,
        IntPtr instance,
        uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
