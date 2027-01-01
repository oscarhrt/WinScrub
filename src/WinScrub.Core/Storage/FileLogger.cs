using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace WinScrub.Core.Storage;

/// <summary>
/// Appends timestamped log lines to a per-day file named <c>winscrub-yyyyMMdd.log</c> in UTC.
/// </summary>
public sealed class FileLogger
{
    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object gate = new object();
    private readonly LogLevel minimumLevel;

    /// <summary>
    /// Creates a logger that writes to <paramref name="directory"/> at or above
    /// <paramref name="minimumLevel"/>.
    /// </summary>
    public FileLogger(string directory, LogLevel minimumLevel)
    {
        if (directory is null)
        {
            throw new ArgumentNullException(nameof(directory));
        }

        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("The log directory must not be empty.", nameof(directory));
        }

        Directory = directory;
        this.minimumLevel = minimumLevel;
    }

    /// <summary>
    /// Directory that holds the daily log files.
    /// </summary>
    public string Directory { get; }

    /// <summary>
    /// Path of today's log file (UTC date), whether or not it has been written yet.
    /// </summary>
    public string? CurrentLogFilePath =>
        Path.Combine(Directory, "winscrub-" + DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

    /// <summary>
    /// Writes an error entry.
    /// </summary>
    public void Error(string message) => Log(LogLevel.Error, message);

    /// <summary>
    /// Writes a warning entry.
    /// </summary>
    public void Warning(string message) => Log(LogLevel.Warning, message);

    /// <summary>
    /// Writes an info entry.
    /// </summary>
    public void Info(string message) => Log(LogLevel.Info, message);

    /// <summary>
    /// Writes a debug entry.
    /// </summary>
    public void Debug(string message) => Log(LogLevel.Debug, message);

    /// <summary>
    /// Writes one entry unless <paramref name="level"/> is less severe than the configured
    /// minimum level (for example, debug entries are dropped when the minimum is info).
    /// </summary>
    public void Log(LogLevel level, string message)
    {
        if (level > minimumLevel)
        {
            return;
        }

        var timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var line = timestamp + " [" + LevelText(level) + "] " + (message ?? "") + "\n";

        lock (gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var path = Path.Combine(
                Directory,
                "winscrub-" + DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
            File.AppendAllText(path, line, Utf8NoBom);
        }
    }

    /// <summary>
    /// Deletes log files older than <paramref name="keepDays"/> days. Returns the number of
    /// deleted files.
    /// </summary>
    public int CleanupOldFiles(int keepDays = 30, DateTime? utcNowUtc = null)
    {
        if (keepDays < 0)
        {
            return 0;
        }

        if (!System.IO.Directory.Exists(Directory))
        {
            return 0;
        }

        var now = utcNowUtc ?? DateTime.UtcNow;
        if (now.Kind == DateTimeKind.Local)
        {
            now = now.ToUniversalTime();
        }

        var cutoff = now.AddDays(-keepDays);
        var deleted = 0;

        lock (gate)
        {
            foreach (var path in System.IO.Directory.GetFiles(Directory, "winscrub-*.log"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!TryParseDate(name, out var date))
                {
                    continue;
                }

                if (date < cutoff)
                {
                    try
                    {
                        File.Delete(path);
                        deleted++;
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        return deleted;
    }

    private static bool TryParseDate(string fileNameWithoutExtension, out DateTime date)
    {
        const string Prefix = "winscrub-";
        date = default;
        if (!fileNameWithoutExtension.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var digits = fileNameWithoutExtension.Substring(Prefix.Length);
        if (digits.Length != 8)
        {
            return false;
        }

        return DateTime.TryParseExact(
            digits,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out date);
    }

    private static string LevelText(LogLevel level)
    {
        switch (level)
        {
            case LogLevel.Error:
                return "ERROR";
            case LogLevel.Warning:
                return "WARNING";
            case LogLevel.Info:
                return "INFO";
            case LogLevel.Debug:
                return "DEBUG";
            default:
                return level.ToString().ToUpperInvariant();
        }
    }
}
