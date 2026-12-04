namespace RibbonWin;

/// <summary>Appends to %APPDATA%\RibbonWin\log.txt; rolls over to log.old.txt at 1 MB. Never throws.</summary>
internal static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RibbonWin");
    private static readonly string FilePath = Path.Combine(Dir, "log.txt");
    private static readonly string OldPath = Path.Combine(Dir, "log.old.txt");

    public static void Info(string msg) => Write("INFO", msg);

    public static void Error(string msg, Exception? ex = null) =>
        Write("ERROR", ex is null ? msg : $"{msg}{Environment.NewLine}{ex}");

    /// <summary>The last <paramref name="count"/> lines of the log (for Copy diagnostic info); empty if unreadable.</summary>
    public static IReadOnlyList<string> Tail(int count)
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return [];
                using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                var lines = new Queue<string>(count + 1);
                while (reader.ReadLine() is { } line)
                {
                    lines.Enqueue(line);
                    if (lines.Count > count) lines.Dequeue();
                }
                return [.. lines];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }

    private static void Write(string level, string msg)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length >= MaxBytes) File.Move(FilePath, OldPath, overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {msg}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down.
            }
        }
    }
}
