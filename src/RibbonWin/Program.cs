using Microsoft.Win32;
using RibbonWin.App;
using RibbonWin.Core;
using RibbonWin.Win32;

namespace RibbonWin;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // First, so the process is PerMonitorV2 DPI-aware and every API reports physical pixels.
        ApplicationConfiguration.Initialize();

        if (args.Contains("--diag", StringComparer.OrdinalIgnoreCase))
        {
            RunDiagnostics();
            return;
        }

        using var mutex = new Mutex(true, @"Local\RibbonWin.SingleInstance", out var firstInstance);
        if (!firstInstance)
        {
            TrayApp.ShowOnce("RibbonWin", "RibbonWin is already running.");
            return;
        }

        // Before any window exists: unhandled UI exceptions go to ThreadException, not a dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        // VirtualDesktops posts to this context; installing it now makes it the one Application.Run pumps.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RibbonWin");
        var (settings, settingsError) = SettingsStore.Load(Path.Combine(dataDir, "settings.json"), Settings.Defaults);

        TrayApp? app = null;
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Unhandled exception on the UI thread; restoring windows and exiting.", e.Exception);
            app?.Pause();
            Application.Exit();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled exception; restoring windows.", e.ExceptionObject as Exception);
            app?.RestoreAll();
        };
        // Pause, not just restore: closing apps must not be re-tiled, and a cancelled logoff leaves a paused app.
        SystemEvents.SessionEnding += (_, _) => app?.Pause();
        Application.ApplicationExit += (_, _) => app?.RestoreAll();

        Log.Info("Starting.");
        app = new TrayApp(settings, Path.Combine(dataDir, "settings.json"), Path.Combine(dataDir, "state.json"), settingsError);
        try
        {
            app.Start();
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
        if (Native.AttachConsole(Native.ATTACH_PARENT_PROCESS))
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });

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

    private static string Format(Rect r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";
}
