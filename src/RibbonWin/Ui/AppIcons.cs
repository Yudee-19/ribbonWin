using System.Diagnostics;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui;

/// <summary>An app's display name (the exe's file description, "Google Chrome") and icon, either of which may be missing.</summary>
internal sealed record AppIdentity(string? Name, WpfMedia.ImageSource? Icon);

/// <summary>
/// App names and icons for Settings › Apps, read from the process image path (<see cref="Drawing.Icon.ExtractAssociatedIcon"/>
/// and the version info) on a worker thread and cached for the run, so the list never waits on the disk. The worker
/// only makes PNG bytes; the WPF image is created on the UI thread (no WPF objects on pool threads).
/// </summary>
internal static class AppIcons
{
    /// <summary>What the worker reads: plain data, no WPF objects.</summary>
    private sealed record Raw(string? Name, byte[]? Png);

    private static readonly Dictionary<string, Task<Raw>> Reads = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The finished identities, built on the UI thread (so only touched there).</summary>
    private static readonly Dictionary<string, AppIdentity> Built = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Call and await on the UI thread (it resumes there): the image is created there.</summary>
    public static async Task<AppIdentity> Get(string imagePath)
    {
        if (Built.TryGetValue(imagePath, out var done)) return done;
        if (!Reads.TryGetValue(imagePath, out var read)) Reads[imagePath] = read = Task.Run(() => Load(imagePath));
        var raw = await read;
        if (Built.TryGetValue(imagePath, out done)) return done; // another row awaited the same read
        var identity = new AppIdentity(raw.Name, raw.Png is { } png ? ToImage(png) : null);
        Built[imagePath] = identity;
        return identity;
    }

    private static WpfMedia.ImageSource? ToImage(byte[] png)
    {
        try
        {
            using var stream = new MemoryStream(png);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException)
        {
            Log.Error("Decoding an app icon failed.", ex);
            return null;
        }
    }

    private static Raw Load(string path)
    {
        string? name = null;
        byte[]? png = null;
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
                using var bitmap = extracted.ToBitmap();
                using var stream = new MemoryStream();
                bitmap.Save(stream, Drawing.Imaging.ImageFormat.Png);
                png = stream.ToArray();
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception)
        {
            Log.Error($"Reading the icon of {Path.GetFileName(path)} failed.", ex);
        }
        return new Raw(name, png);
    }
}
