using System.Diagnostics;
using System.Globalization;
using static GestureSpike.Native;

namespace GestureSpike;

/// <summary>
/// THROWAWAY spike: touchpad "carousel" for RibbonWin. See README.md. Never touches windows in --probe mode;
/// otherwise every exit path (hotkey, Ctrl+C, console close, crash) restores the windows' original rects.
/// </summary>
internal static class Program
{
    public const int MaxWindows = 8;
    private static readonly string RecoveryFile = Path.Combine(Path.GetTempPath(), "GestureSpike.restore.txt");

    private static readonly object ShutdownLock = new();
    private static bool _shutDown;
    private static List<Column> _cols = [];
    private static nint _originalForeground;
    private static Carousel? _carousel;
    private static WheelInput? _wheel;
    private static MessageWindow? _window;
    private static ConsoleCtrlHandler? _ctrlHandler; // keep alive

    [STAThread]
    private static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(-4); // PER_MONITOR_AWARE_V2
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if (args.Contains("--probe")) return Probe();
        if (args.Contains("--restore")) return RestoreFromFile();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Console.WriteLine($"CRASH: {e.ExceptionObject}");
            Shutdown();
        };
        _ctrlHandler = type =>
        {
            Shutdown();
            Environment.Exit(0);
            return true;
        };
        SetConsoleCtrlHandler(_ctrlHandler, true);

        try
        {
            return Run();
        }
        finally
        {
            Shutdown();
        }
    }

    private static int Run()
    {
        Console.WriteLine("GestureSpike - touchpad carousel prototype (throwaway)");
        Console.WriteLine("  Three fingers left/right on the touchpad slide the strip; lift to settle on a column.");
        Console.WriteLine("  Fallback: hold Alt + two-finger sideways scroll (or Alt + mouse wheel).");
        Console.WriteLine("  Quit: Ctrl+Alt+Q, Ctrl+C here, or close this console. Windows go back where they were.");
        Console.WriteLine();

        if (File.Exists(RecoveryFile))
        {
            Console.WriteLine($"A previous run did not restore cleanly ({RecoveryFile}).");
            Console.WriteLine("Run `GestureSpike --restore` first (or delete that file if your windows are fine).");
            return 1;
        }
        if (Process.GetProcessesByName("RibbonWin").Length > 0)
            Console.WriteLine("WARNING: RibbonWin is running. Quit it first or the two will fight over windows.\n");

        var pads = TouchpadInput.FindTouchpads();
        Console.WriteLine(pads.Count == 0
            ? "NO PRECISION TOUCHPAD FOUND. Only the Alt+wheel fallback will work."
            : $"Precision touchpad(s): {string.Join("; ", pads)}");

        var primary = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
        var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(primary, ref mi);
        var cols = FindWindows(primary);
        if (cols.Count == 0) { Console.WriteLine("No eligible windows on the primary monitor."); return 1; }

        Console.WriteLine($"\nWill tile {cols.Count} window(s) on the primary monitor, left to right:");
        foreach (var c in cols) Console.WriteLine($"  - {Carousel.Trunc(c.Title)}{(c.WasMaximized ? " (maximized)" : "")}");
        Console.Write("\nPress Enter to start (Ctrl+C to cancel)... ");
        Console.ReadLine();

        _originalForeground = GetForegroundWindow();
        WriteRecoveryFile(cols);
        lock (ShutdownLock) _cols = cols; // from here on, Shutdown restores them

        _carousel = new Carousel(cols, mi.rcWork);
        _carousel.InitialLayout();
        _carousel.Start();

        _window = new MessageWindow(new TouchpadInput(_carousel, _carousel.WorkWidth));
        if (pads.Count > 0)
            Console.WriteLine(TouchpadInput.Register(_window.Handle)
                ? "Registered for touchpad raw input."
                : $"Touchpad raw input registration FAILED (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}).");
        if (!RegisterHotKey(_window.Handle, 1, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Q))
            Console.WriteLine("WARNING: Ctrl+Alt+Q is taken by another app; use Ctrl+C in this console to quit.");
        _wheel = new WheelInput(_carousel);

        Console.WriteLine($"Ready. Sensitivity {TouchpadInput.Sensitivity}, async={Carousel.UseAsyncWindowPos}, " +
                          $"edge clamp={Carousel.ClampToEdgeSliver}. Metrics print after each gesture.\n");
        Application.Run(); // until Ctrl+Alt+Q
        return 0;
    }

    /// <summary>Visible, non-minimized, captioned, resizable, non-tool, unowned, uncloaked windows on the primary monitor.</summary>
    private static List<Column> FindWindows(nint primary)
    {
        var skip = new HashSet<nint> { GetShellWindow() };
        var console = GetConsoleWindow();
        if (console != 0) { skip.Add(console); skip.Add(GetWindow(console, GW_OWNER)); } // Windows Terminal owns the pseudo-console
        int self = Environment.ProcessId;
        bool selfElevated = IsProcessElevated(0);
        string[] shellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

        var found = new List<(nint Hwnd, int Left)>();
        EnumWindows((h, _) =>
        {
            if (skip.Contains(h) || !IsWindowVisible(h) || IsIconic(h)) return true;
            long style = GetWindowLongPtr(h, GWL_STYLE), ex = GetWindowLongPtr(h, GWL_EXSTYLE);
            if ((style & WS_CAPTION) != WS_CAPTION || (style & WS_THICKFRAME) == 0 || (ex & WS_EX_TOOLWINDOW) != 0) return true;
            if (GetWindow(h, GW_OWNER) != 0) return true;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST) != primary) return true;
            if (shellClasses.Contains(ClassName(h))) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == self) return true;
            if (!selfElevated && IsProcessElevated(pid)) return true; // UIPI: we could not move it
            if (IsHungAppWindow(h)) return true;
            found.Add((h, VisibleBounds(h).Left));
            return true;
        }, 0);

        var cols = new List<Column>();
        foreach (var (h, _) in found.OrderBy(f => f.Left).Take(MaxWindows))
        {
            var p = new WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (!GetWindowPlacement(h, ref p) || !GetWindowRect(h, out var outer)) continue;
            cols.Add(new Column(h, outer, p, IsZoomed(h), Title(h)));
        }
        return cols;
    }

    /// <summary>Idempotent; safe from any thread (hotkey, Ctrl+C handler, crash handler, finally).</summary>
    private static void Shutdown()
    {
        lock (ShutdownLock)
        {
            if (_shutDown) return;
            _shutDown = true;
            try { _carousel?.Stop(); } catch { /* keep going: restoring matters more */ }
            try { _wheel?.Dispose(); } catch { }
            try { if (_window != null) TouchpadInput.Register(_window.Handle, remove: true); } catch { }
            if (_cols.Count == 0) return;
            Console.WriteLine("\nRestoring windows...");
            Carousel.RestoreAll(_cols, _originalForeground);
            try { File.Delete(RecoveryFile); } catch { }
            Console.WriteLine("Restored. Bye.");
        }
    }

    // ---- Recovery file (only matters after a hard kill) ---------------------------------------------------------

    private static void WriteRecoveryFile(List<Column> cols)
    {
        var lines = cols.Select(c =>
        {
            var o = c.OriginalOuter; var n = c.OriginalPlacement.rcNormalPosition;
            return string.Join(' ', ((long)c.Hwnd).ToString(CultureInfo.InvariantCulture), c.WasMaximized ? 1 : 0,
                o.Left, o.Top, o.Right, o.Bottom, n.Left, n.Top, n.Right, n.Bottom);
        });
        File.WriteAllLines(RecoveryFile, lines);
    }

    private static int RestoreFromFile()
    {
        if (!File.Exists(RecoveryFile)) { Console.WriteLine("Nothing to restore."); return 0; }
        var cols = new List<Column>();
        foreach (var line in File.ReadAllLines(RecoveryFile))
        {
            var f = line.Split(' ').Select(s => long.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            nint h = (nint)f[0];
            if (!IsWindow(h)) continue;
            var p = new WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<WINDOWPLACEMENT>() };
            GetWindowPlacement(h, ref p);
            p.rcNormalPosition = new RECT { Left = (int)f[6], Top = (int)f[7], Right = (int)f[8], Bottom = (int)f[9] };
            var outer = new RECT { Left = (int)f[2], Top = (int)f[3], Right = (int)f[4], Bottom = (int)f[5] };
            cols.Add(new Column(h, outer, p, f[1] == 1, Title(h)));
        }
        Carousel.RestoreAll(cols, GetForegroundWindow());
        File.Delete(RecoveryFile);
        Console.WriteLine($"Restored {cols.Count} window(s).");
        return 0;
    }

    // ---- --probe: touchpad detection only; never touches a window -----------------------------------------------

    private static int Probe()
    {
        Console.WriteLine("Probe mode: no windows will be moved. Listing precision touchpads...");
        var allHid = new List<string>();
        var pads = TouchpadInput.FindTouchpads(allHid);
        if (pads.Count == 0)
        {
            Console.WriteLine("NO PRECISION TOUCHPAD FOUND (HID usage page 0x0D, usage 0x05). HID devices seen:");
            foreach (var h in allHid) Console.WriteLine($"  {h}");
            return 2;
        }
        foreach (var p in pads) Console.WriteLine($"  {p}");
        var touchpad = new TouchpadInput(null, 1920);
        var window = new MessageWindow(touchpad);
        bool ok = TouchpadInput.Register(window.Handle);
        Console.WriteLine(ok ? "Registered (RIDEV_INPUTSINK). Touch the pad for 10 seconds..." : "Registration FAILED.");
        var timer = new System.Windows.Forms.Timer { Interval = 10_000 };
        timer.Tick += (_, _) => Application.ExitThread();
        timer.Start();
        Application.Run();
        TouchpadInput.Register(window.Handle, remove: true);
        Console.WriteLine($"Done. Touchpad frames received: {touchpad.FramesSeen}.");
        return 0;
    }

    /// <summary>Message-only window: receives WM_INPUT (touchpad) and WM_HOTKEY (Ctrl+Alt+Q).</summary>
    private sealed class MessageWindow : NativeWindow
    {
        private readonly TouchpadInput _touchpad;

        public MessageWindow(TouchpadInput touchpad)
        {
            _touchpad = touchpad;
            CreateHandle(new CreateParams { Parent = -3 }); // HWND_MESSAGE
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT) _touchpad.HandleWmInput(m.LParam); // then DefWindowProc (cleanup)
            else if (m.Msg == WM_HOTKEY) { Application.ExitThread(); return; }
            base.WndProc(ref m);
        }
    }
}
