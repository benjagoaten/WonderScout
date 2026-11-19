using System.Text;

namespace FM27YouthRadar.Core.Logging;

/// <summary>
/// Minimal thread-safe file logger. Writes to log.txt next to the .exe.
/// "static class" = like a Lua module table: you call Log.Info(...) without creating an object.
/// </summary>
public static class Log
{
    private static readonly object Sync = new();
    private static string _path = Path.Combine(AppContext.BaseDirectory, "log.txt");
    private const long MaxBytes = 5 * 1024 * 1024; // rotate at 5 MB

    /// <summary>Also print Warn/Error lines to the console.</summary>
    public static bool EchoToConsole { get; set; } = true;

    /// <summary>Write Debug lines (very verbose). Off by default.</summary>
    public static bool DebugEnabled { get; set; }

    public static string FilePath => _path;

    public static void Init(string? path = null)
    {
        if (path != null) _path = path;
        try
        {
            var fi = new FileInfo(_path);
            if (fi.Exists && fi.Length > MaxBytes)
            {
                var old = _path + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(_path, old);
            }
        }
        catch { /* logging must never crash the app */ }

        Write("INFO", "==================================================================");
        Write("INFO", $"FM27 Youth Radar session start. OS={Environment.OSVersion}, " +
                      $".NET={Environment.Version}, 64-bit={Environment.Is64BitProcess}");
    }

    public static void Debug(string message) { if (DebugEnabled) Write("DEBUG", message); }
    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null)
        => Write("ERROR", ex == null ? message : $"{message}{Environment.NewLine}{ex}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level,-5}] {message}";
        lock (Sync) // "lock" = only one thread at a time may run this block
        {
            try { File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8); }
            catch { /* ignore disk errors */ }
        }

        if (EchoToConsole && (level == "WARN" || level == "ERROR"))
        {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = level == "ERROR" ? ConsoleColor.Red : ConsoleColor.Yellow;
            Console.WriteLine($"[{level}] {message}");
            Console.ForegroundColor = prev;
        }
    }
}
