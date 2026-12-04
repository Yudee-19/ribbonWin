using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Wpf = System.Windows;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui;

/// <summary>An app's display name (the exe's file description, "Google Chrome") and icon, either of which may be missing.</summary>
internal sealed record AppIdentity(string? Name, WpfMedia.ImageSource? Icon);

/// <summary>
/// App names and icons for Settings › Apps, read from the process image path (<see cref="Drawing.Icon.ExtractAssociatedIcon"/>
/// and the version info) on a worker thread and cached for the run, so the list never waits on the disk.
/// </summary>
internal static class AppIcons
{
    private static readonly Dictionary<string, Task<AppIdentity>> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Call on the UI thread. The task completes off it; continue on the UI thread to use the result.</summary>
    public static Task<AppIdentity> Get(string imagePath)
    {
        if (!Cache.TryGetValue(imagePath, out var task)) Cache[imagePath] = task = Task.Run(() => Load(imagePath));
        return task;
    }

    private static AppIdentity Load(string path)
    {
        string? name = null;
        WpfMedia.ImageSource? icon = null;
        try
        {
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(description)) name = description;
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            // No version info: the process name is shown.
        }
        try
        {
            using var extracted = Drawing.Icon.ExtractAssociatedIcon(path);
            if (extracted is not null)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(extracted.Handle, Wpf.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze(); // usable from the UI thread
                icon = source;
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception)
        {
            Log.Error($"Reading the icon of {Path.GetFileName(path)} failed.", ex);
        }
        return new AppIdentity(name, icon);
    }
}
