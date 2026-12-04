using RibbonWin.Win32;
using static RibbonWin.Win32.UiNative;

namespace RibbonWin.Ui;

/// <summary>
/// The first instance owns a message-only window titled <see cref="WindowTitle"/>. A second launch finds it, lets it
/// take the foreground, and posts <see cref="MessageName"/>; the first instance then opens Settings. The mutex in
/// Program still decides which instance is first.
/// </summary>
internal sealed class SingleInstance : NativeWindow, IDisposable
{
    private const string WindowTitle = "RibbonWin.SingleInstance";
    private const string MessageName = "RibbonWin.ShowSettings";
    private const int FindAttempts = 50;
    private const int FindDelayMs = 100;

    private readonly uint _message;

    /// <summary>Raised on the UI thread when another launch asks for Settings.</summary>
    public event Action? ShowSettingsRequested;

    public SingleInstance()
    {
        _message = RegisterWindowMessage(MessageName);
        CreateHandle(new CreateParams { Caption = WindowTitle, Parent = HWND_MESSAGE });
        // A non-elevated second launch may still ask an elevated first instance.
        if (_message != 0) ChangeWindowMessageFilterEx(Handle, _message, MSGFLT_ALLOW, 0);
    }

    /// <summary>
    /// From the second launch: asks the running instance to open Settings. Retries for up to 5 s, as the first
    /// instance may still be starting (it holds the mutex before its window exists). False if it never answered.
    /// </summary>
    public static bool SignalFirstInstance()
    {
        uint message = RegisterWindowMessage(MessageName);
        if (message == 0) return false;
        for (int i = 0; i < FindAttempts; i++)
        {
            var hwnd = FindWindowEx(HWND_MESSAGE, 0, null, WindowTitle);
            if (hwnd != 0)
            {
                // This launch was started by the user, so it may hand its foreground right to the first instance.
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                AllowSetForegroundWindow(pid);
                return PostMessage(hwnd, message, 0, 0);
            }
            Thread.Sleep(FindDelayMs);
        }
        return false;
    }

    public void Dispose()
    {
        if (Handle != 0) DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (_message != 0 && m.Msg == (int)_message)
        {
            ShowSettingsRequested?.Invoke();
            return;
        }
        base.WndProc(ref m);
    }
}
