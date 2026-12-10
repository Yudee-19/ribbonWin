using Microsoft.Win32;
using RibbonWin.App;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Ui;
using RibbonWin.Win32;

namespace RibbonWin;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // First, so the process is PerMonitorV2 DPI-aware and every API reports physical pixels.
        ApplicationConfiguration.Initialize();

        if (args.Contains("--diag-gestures", StringComparer.OrdinalIgnoreCase))
        {
            RunGestureDiagnostics();
            return;
        }

        if (args.Contains("--diag", StringComparer.OrdinalIgnoreCase))
        {
            RunDiagnostics();
            return;
        }

        if (args.Contains("--preview-ui", StringComparer.OrdinalIgnoreCase))
        {
            // Against a fake controller: no mutex, no tiler, no hooks, no hotkeys, no tray icon.
            PreviewUi.Run(args);
            return;
        }

        using var mutex = new Mutex(true, @"Local\RibbonWin.SingleInstance", out var firstInstance);
        if (!firstInstance)
        {
            // Windows restarting RibbonWin after an update while another copy already runs (started with Windows):
            // nothing to do, and no Settings window popping up.
            if (AppRestart.IsRestart(args))
            {
                Log.Info("Restarted by Windows, but RibbonWin is already running.");
                return;
            }
            // Decision 4: a second launch opens Settings in the running instance.
            if (!SingleInstance.SignalFirstInstance()) Log.Info("Second launch: the running instance did not answer.");
            return;
        }

        // Before any window exists: unhandled UI exceptions go to ThreadException, not a dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        // VirtualDesktops posts to this context; installing it now makes it the one Application.Run pumps.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RibbonWin");
        var settingsPath = Path.Combine(dataDir, "settings.json");
        // Before loading, which writes the defaults: a true first run has neither file (an upgrader has settings.json).
        bool firstRun = WelcomeTour.IsFirstRun(File.Exists(settingsPath), File.Exists(Path.Combine(dataDir, "ui-state.json")));
        var load = SettingsStore.LoadDetailed(settingsPath, Settings.Defaults, backUpBadFile: true);

        TrayApp? app = null;
        // WinForms callbacks report here; WPF's dispatcher (UiHost) reports to the same handler.
        void OnUiThreadCrash(Exception ex)
        {
            Log.Error("Unhandled exception on the UI thread; restoring windows and exiting.", ex);
            KeySender.ReleaseHeldKeys(); // first: the paused app switcher may hold Alt
            app?.NoteCrash();
            app?.PauseForExit(); // not remembered: the next start tiles as the user left it
            Application.Exit();
        }
        Application.ThreadException += (_, e) => OnUiThreadCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled exception; restoring windows.", e.ExceptionObject as Exception);
            KeySender.ReleaseHeldKeys();
            app?.RestoreAll();
        };
        // Pause, not just restore: closing apps must not be re-tiled, and a cancelled logoff leaves a paused app. Not
        // remembered as the user's pause: after the shutdown RibbonWin starts as the user left it (PauseMemory).
        SystemEvents.SessionEnding += (_, _) => app?.PauseForExit();
        Application.ApplicationExit += (_, _) =>
        {
            KeySender.ReleaseHeldKeys();
            app?.RestoreAll();
        };

        Log.Info(AppRestart.IsRestart(args) ? "Starting (restarted by Windows after an update)." : "Starting.");
        app = new TrayApp(load, settingsPath, Path.Combine(dataDir, "state.json"), firstRun, OnUiThreadCrash);
        try
        {
            app.Start();
            AppRestarter.Register();
            Application.Run(app);
        }
        finally
        {
            app.Dispose();
            Log.Info("Exited.");
        }
    }

    /// <summary>`RibbonWin.exe --diag`: prints what the app sees to the parent console, then exits.</summary>
    private static void RunDiagnostics()
    {
        AttachParentConsole();

        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RibbonWin", "settings.json");
        var (settings, error) = SettingsStore.Load(settingsPath, Settings.Defaults);
        if (error is not null) Console.WriteLine($"Settings: {error} (using defaults)");
        var ignore = new IgnoreList(settings.Ignore);

        // --diag never subscribes to CurrentChanged, so this context's queue is never pumped or needed.
        using var desktops = new VirtualDesktops(new WindowsFormsSynchronizationContext());
        var query = new WindowQuery(desktops);

        Console.WriteLine("== Monitors ==");
        foreach (var m in Monitors.All())
            Console.WriteLine($"{m.DevicePath}  work={Format(m.WorkArea)}  bounds={Format(m.Bounds)}  primary={m.IsPrimary}");

        Console.WriteLine("== Keyboard: Ctrl + Alt shortcuts that type a character (AltGr) on the active layout ==");
        var altGr = ShortcutRules.AltGrClashes(HotkeyParser.ParseAll(settings.Hotkeys).Ok, KeyboardLayout.TypedBy);
        Console.WriteLine(altGr.Count == 0 ? "none" : string.Join(Environment.NewLine,
            altGr.Select(c => $"{ShortcutRules.Display(c.Key)} types {c.Typed} ({c.Action})")));
        foreach (var letter in "NPRKSEQ")
            if (KeyboardLayout.TypedBy(new Hotkey(KeyModifiers.Ctrl | KeyModifiers.Alt, letter)) is { } typed)
                Console.WriteLine($"  (probe) Ctrl + Alt + {letter} types {typed}");
        Console.WriteLine();

        var current = desktops.Current();
        Console.WriteLine();
        Console.WriteLine("== Current desktop ==");
        Console.WriteLine(current);

        Console.WriteLine();
        Console.WriteLine($"== Visible top-level windows (selfElevated={query.SelfElevated}) ==");
        foreach (var hwnd in query.TopLevelWindows())
        {
            var f = query.Facts(hwnd, current);
            if (!f.Visible) continue;
            var manageable = Eligibility.IsManageable(f, ignore, query.SelfElevated);
            Console.WriteLine(
                $"0x{hwnd:X8}  {f.ProcessName}  [{f.ClassName}]  \"{query.Title(hwnd)}\"  " +
                $"bounds={Format(query.VisibleBounds(hwnd))}  Cloak={f.Cloak}  desktop={f.DesktopId}  manageable={manageable}");
        }
    }

    /// <summary>
    /// `RibbonWin.exe --diag-gestures`: for 15 s, prints the touchpad, each gesture event and contact-count changes.
    /// Read-only: never moves windows, never sends keys, and installs no mouse hook.
    /// </summary>
    private static void RunGestureDiagnostics()
    {
        const int Seconds = 15;
        AttachParentConsole();

        Console.WriteLine("== Touchpads ==");
        var pads = TouchpadReader.FindTouchpads();
        if (pads.Count == 0) Console.WriteLine("No Precision Touchpad found.");
        foreach (var pad in pads) Console.WriteLine(pad);
        Console.WriteLine($"Windows' own three-finger swipes: {(KeySender.WindowsThreeFingerSwipesEnabled() ? "ON" : "off")}");
        Console.WriteLine();

        using var reader = new TouchpadReader();
        if (!reader.Start())
        {
            Console.WriteLine("Touchpad raw input not started (no touchpad, or registration failed).");
            return;
        }
        Console.WriteLine($"Listening for {Seconds} s. Use three fingers on the touchpad...");

        var recognizer = new GestureRecognizer();
        int lastContacts = -1, framesThisSecond = 0;
        bool touchedThisSecond = false;
        reader.DeviceSeen += text => Console.WriteLine($"Touchpad device seen: {text}");
        reader.Frame += f =>
        {
            framesThisSecond++;
            if (f.Contacts > 0) touchedThisSecond = true;
            if (f.Contacts != lastContacts)
            {
                Console.WriteLine($"{f.TimeMs,9:F1} ms  contacts={f.Contacts}  x={f.X:F3} y={f.Y:F3}");
                lastContacts = f.Contacts;
            }
            foreach (var e in recognizer.Feed(f))
                Console.WriteLine($"{f.TimeMs,9:F1} ms  {e}");
        };

        // Frames per second while fingers are down: a pad that goes quiet while fingers rest shows as a drop here
        // (RibbonWin settles a slide after 1 s without frames).
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var rate = new System.Windows.Forms.Timer { Interval = 1000 };
        rate.Tick += (_, _) =>
        {
            if (touchedThisSecond || lastContacts > 0)
                Console.WriteLine($"{clock.Elapsed.TotalSeconds,7:F0} s    frames/s={framesThisSecond}  contacts={lastContacts}");
            framesThisSecond = 0;
            touchedThisSecond = false;
        };
        rate.Start();

        // Passive wheel observer (never swallows): shows whether wheel / two-finger scroll events reach a low-level
        // mouse hook at all, which is what Alt+scroll relies on.
        int wheelEvents = 0;
        Native.LowLevelMouseProc observe = (nCode, wParam, lParam) =>
        {
            if (nCode >= 0 && (wParam == Native.WM_MOUSEWHEEL || wParam == Native.WM_MOUSEHWHEEL) && wheelEvents++ < 60)
            {
                var info = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                bool alt = (Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) != 0;
                Console.WriteLine($"{clock.Elapsed.TotalMilliseconds,9:F1} ms  wheel {(wParam == Native.WM_MOUSEHWHEEL ? "H" : "V")} delta={(short)(info.mouseData >> 16)} alt={alt} pt=({info.pt.X},{info.pt.Y}) injected={(info.flags & 1) != 0}");
            }
            return Native.CallNextHookEx(0, nCode, wParam, lParam);
        };
        nint wheelHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, observe, Native.GetModuleHandle(null), 0);
        Console.WriteLine(wheelHook != 0 ? "Wheel observer on: also try Alt + two-finger scroll." : "Wheel observer failed to install.");

        using var timer = new System.Windows.Forms.Timer { Interval = Seconds * 1000 };
        timer.Tick += (_, _) => Application.ExitThread();
        timer.Start();
        Application.Run();
        if (wheelHook != 0) Native.UnhookWindowsHookEx(wheelHook);
        GC.KeepAlive(observe);
        Console.WriteLine($"Wheel events seen: {wheelEvents}");
        reader.Stop();
        Console.WriteLine("Done.");
    }

    private static void AttachParentConsole()
    {
        if (Native.AttachConsole(Native.ATTACH_PARENT_PROCESS))
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
    }

    private static string Format(Rect r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";
}
