using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using WindowsMemo.Models;

namespace WindowsMemo.Interop;

internal sealed class NewNoteHotkey(Action createNote) : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const int HotkeyId = 1;
    private const int AlreadyRegistered = 1409;
    private const uint Alt = 0x0001;
    private const uint Ctrl = 0x0002;
    private const uint Shift = 0x0004;
    private const uint NoRepeat = 0x4000;
    private HwndSource? _active;
    private HwndSource? _pending;
    private bool _disposed;
    internal string? StartupError { get; private set; }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

    internal void Initialize(NewNoteShortcut? shortcut)
    {
        StartupError = Prepare(shortcut);
        if (StartupError is null) Apply();
    }

    internal string? Prepare(NewNoteShortcut? value)
    {
        if (_disposed) return "앱을 종료하고 있어 단축키를 등록할 수 없습니다.";
        if (value is not { } shortcut) return null;

        uint modifiers = NoRepeat | Ctrl | (shortcut.UseShift ? Shift : Alt);
        HwndSource source;
        try
        {
            source = new HwndSource(new HwndSourceParameters("WindowsMemo.NewNoteHotkey")
            {
                ParentWindow = new IntPtr(-3), // HWND_MESSAGE
                WindowStyle = 0,
                HwndSourceHook = OnMessage
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return "Windows에 단축키를 등록하지 못했습니다.";
        }
        if (!RegisterHotKey(source.Handle, HotkeyId, modifiers, (uint)shortcut.Letter))
        {
            int error = Marshal.GetLastWin32Error();
            source.Dispose();
            return error == AlreadyRegistered
                ? $"{shortcut.Label} 조합이 이미 사용 중입니다. 다른 조합을 선택하세요."
                : $"{shortcut.Label} 조합을 Windows에 등록하지 못했습니다. 다른 조합을 선택하세요.";
        }
        _pending = source;
        return null;
    }

    internal void Apply()
    {
        if (_disposed) return;
        Release(_active);
        _active = _pending;
        _pending = null;
        StartupError = null;
    }

    internal void Cancel()
    {
        Release(_pending);
        _pending = null;
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != HotkeyMessage || wParam != HotkeyId) return 0;
        handled = true;
        if (_active?.Handle == window) createNote();
        return 0;
    }

    private static void Release(HwndSource? source)
    {
        if (source is null) return;
        UnregisterHotKey(source.Handle, HotkeyId);
        source.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cancel();
        Release(_active);
        _active = null;
    }
}
