using System.Globalization;
using System.Text;

namespace WinScrub.Linux.Core.Storage;

/// <summary>
/// Leveled file logger. Log files are written to the XDG state directory under logs/ and
/// rotated by date; old files are pruned according to logRetentionDays. A logging failure
/// never breaks a command.
/// </summary>
public sealed class FileLogger
{
    private readonly string _directory;
    private readonly LogLevel _minimumLevel;
    private readonly int _retentionDays;

    public FileLogger(string directory, LogLevel minimumLevel, int retentionDays)
    {
        _directory = directory;
        _minimumLevel = minimumLevel;
        _retentionDays = retentionDays;
    }

    public string Directory => _directory;

    public bool IsEnabled(LogLevel level) => level <= _minimumLevel;

    public void Error(string message) => Write(LogLevel.Error, message);

    public void Warning(string message) => Write(LogLevel.Warning, message);

    public void Info(string message) => Write(LogLevel.Info, message);

    public void Debug(string message) => Write(LogLevel.Debug, message);

    public void Write(LogLevel level, string message)
    {
        if (!IsEnabled(level))
        {
            return;
        }

        try
        {
            System.IO.Directory.CreateDirectory(_directory);
            var now = DateTimeOffset.Now;
            var path = System.IO.Path.Combine(_directory, $"winscrub-{now:yyyyMMdd}.log");
            var line = $"{now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)} [{LogLevels.ToText(level).ToUpperInvariant()}] {message}{Environment.NewLine}";
            File.AppendAllText(path, line, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Logging is best-effort; the CLI must still complete its work.
        }
    }

    /// <summary>Deletes winscrub-*.log files older than the retention window.</summary>
    public int PruneOldLogs()
    {
        if (_retentionDays <= 0)
        {
            return 0;
        }

        try
        {
            if (!System.IO.Directory.Exists(_directory))
            {
                return 0;
            }

            var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
            var removed = 0;
            foreach (var file in System.IO.Directory.EnumerateFiles(_directory, "winscrub-*.log"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                        removed++;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            return removed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
