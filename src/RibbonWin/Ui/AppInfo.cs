using System.Diagnostics;
using System.Reflection;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;

namespace RibbonWin.Ui;

/// <summary>Build-time facts about the app, and the read-only checks Settings shows (shared by the app and --preview-ui).</summary>
internal static class AppInfo
{
    /// <summary>
    /// Where Help › Report a problem goes (decision 5): set by the owner before release. While empty, the Report button
    /// is hidden and Copy diagnostic info remains.
    /// </summary>
    public const string ReportProblemUrl = "";

    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>%APPDATA%\RibbonWin, as the app sees it (packaged too: Windows redirects it, see <see cref="RealPath"/>).</summary>
    public static string DataDir { get; } = Path.Combine(AppData, "RibbonWin");

    /// <summary>Running from the MSIX package (the Store build).</summary>
    public static bool IsPackaged { get; } = Toasts.IsPackaged();

    /// <summary>
    /// Packaged: the package's LocalCache\Roaming folder, where Windows puts the files the app creates under %APPDATA%.
    /// Null when unpackaged (and in the unpackaged build, which has no packaged code), or if Windows couldn't say.
    /// </summary>
    private static readonly Lazy<string?> RedirectedAppData = new(() =>
    {
#if RIBBONWIN_MSIX
        if (!IsPackaged) return null;
        try
        {
            return Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path, "Roaming");
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException
                                       or UnauthorizedAccessException)
        {
            Log.Error("Reading the package's LocalCache folder failed.", ex);
            return null;
        }
#else
        return null;
#endif
    });

    /// <summary>
    /// The path another app (Notepad, File Explorer) must use for a file or folder under %APPDATA%\RibbonWin: the file
    /// the app is actually using (<see cref="DataPaths.Real"/>). Unpackaged, the path itself.
    /// </summary>
    public static string RealPath(string path) =>
        DataPaths.Real(path, AppData, RedirectedAppData.Value, p => File.Exists(p) || Directory.Exists(p),
            redirected => Directory.Exists(redirected) || SameFile(path, redirected));

    /// <summary>
    /// Whether the redirected copy is what the app reads at <paramref name="path"/> (its merged view): same size, same
    /// write time and same bytes. A real file changed in place differs from a stale redirected copy.
    /// </summary>
    private static bool SameFile(string path, string redirected)
    {
        try
        {
            var seen = new FileInfo(path);
            var copy = new FileInfo(redirected);
            if (!seen.Exists || !copy.Exists || seen.Length != copy.Length || seen.LastWriteTimeUtc != copy.LastWriteTimeUtc)
                return false;
            return File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(redirected));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // can't tell: the redirected copy is where new writes go
        }
    }

    /// <summary>"1.0.0" (the informational version without the source-revision suffix).</summary>
    public static string Version { get; } = ReadVersion();

    public static ReadinessState GestureReadiness() =>
        Readiness.For(TouchpadReader.IsPresent(), KeySender.WindowsThreeFingerSwipesEnabled());

    public static void OpenTouchpadSettings() => OpenUri("ms-settings:devices-touchpad");

    /// <summary>Opens a URI with the shell; false (logged) if Windows couldn't.</summary>
    public static bool OpenUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Error($"Opening {uri} failed.", ex);
            return false;
        }
    }

    /// <summary>The text Copy diagnostic info puts on the clipboard (<see cref="Diagnostics.Build"/>: titles redacted).</summary>
    public static string DiagnosticInfo(Settings settings)
    {
        var monitors = Monitors.All().Select(m =>
            $"{m.WorkArea.Width}x{m.WorkArea.Height} work at ({m.WorkArea.X},{m.WorkArea.Y}), "
            + $"{m.Bounds.Width}x{m.Bounds.Height} bounds{(m.IsPrimary ? ", primary" : "")}");
        var pads = TouchpadReader.FindTouchpads();
        var touchpad = (pads.Count == 0 ? "no Precision Touchpad" : string.Join("; ", pads))
            + $" · Windows' three-finger swipes {(KeySender.WindowsThreeFingerSwipesEnabled() ? "on" : "off")}";
        var os = $"{Environment.OSVersion.VersionString}";
        return Diagnostics.Build(monitors, touchpad, SettingsStore.Serialize(settings), $"{Version} on {os}", Log.Tail(200));
    }

    private static string ReadVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(info)) return info.Split('+')[0];
        return assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    }
}
