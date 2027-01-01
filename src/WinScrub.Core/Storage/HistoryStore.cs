using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WinScrub.Core.Storage;

/// <summary>
/// Stores clean runs as an append-only JSON Lines file and exports single runs as JSON or CSV.
/// </summary>
public sealed class HistoryStore
{
    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions LineOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions ExportOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object gate = new object();

    /// <summary>
    /// Creates a store for the given history file path.
    /// </summary>
    public HistoryStore(string filePath)
    {
        if (filePath is null)
        {
            throw new ArgumentNullException(nameof(filePath));
        }

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("The history file path must not be empty.", nameof(filePath));
        }

        FilePath = filePath;
    }

    /// <summary>
    /// Path of the history file.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Appends one record as a single JSON line. The file and its directory are created on demand.
    /// </summary>
    public void Append(CleanHistoryRecord record)
    {
        if (record is null)
        {
            throw new ArgumentNullException(nameof(record));
        }

        var line = JsonSerializer.Serialize(record, LineOptions);

        lock (gate)
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(FilePath, line + "\n", Utf8NoBom);
        }
    }

    /// <summary>
    /// Reads every valid record in file order. Missing files yield an empty list and damaged
    /// lines are skipped without throwing.
    /// </summary>
    public IReadOnlyList<CleanHistoryRecord> ReadAll()
    {
        lock (gate)
        {
            var records = new List<CleanHistoryRecord>();
            if (!File.Exists(FilePath))
            {
                return records;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(FilePath, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return records;
            }

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var record = JsonSerializer.Deserialize<CleanHistoryRecord>(line, LineOptions);
                    if (record is not null)
                    {
                        records.Add(record);
                    }
                }
                catch (JsonException)
                {
                    // Damaged lines are skipped so one truncated write cannot hide the rest.
                }
            }

            return records;
        }
    }

    /// <summary>
    /// Exports one record as indented JSON.
    /// </summary>
    public string ExportJson(CleanHistoryRecord record)
    {
        if (record is null)
        {
            throw new ArgumentNullException(nameof(record));
        }

        return JsonSerializer.Serialize(record, ExportOptions);
    }

    /// <summary>
    /// Exports the file list of one record as CSV with a <c>path,bytes,status,reason</c> header.
    /// </summary>
    public string ExportCsv(CleanHistoryRecord record)
    {
        if (record is null)
        {
            throw new ArgumentNullException(nameof(record));
        }

        var builder = new StringBuilder();
        builder.Append("path,bytes,status,reason\n");

        if (record.FileEntries is null)
        {
            return builder.ToString();
        }

        foreach (var file in record.FileEntries)
        {
            if (file is null)
            {
                continue;
            }

            builder.Append(EscapeCsv(file.Path ?? ""));
            builder.Append(',');
            builder.Append(file.Bytes.ToString(CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(EscapeCsv(file.Status ?? ""));
            builder.Append(',');
            builder.Append(EscapeCsv(file.Reason ?? ""));
            builder.Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Removes whole records older than <paramref name="retentionDays"/> days and atomically
    /// rewrites the file. A non-positive retention keeps everything.
    /// </summary>
    public int Prune(int retentionDays, DateTime utcNowUtc)
    {
        if (retentionDays <= 0)
        {
            return 0;
        }

        if (utcNowUtc.Kind == DateTimeKind.Local)
        {
            utcNowUtc = utcNowUtc.ToUniversalTime();
        }

        var cutoff = utcNowUtc.AddDays(-retentionDays);

        lock (gate)
        {
            if (!File.Exists(FilePath))
            {
                return 0;
            }

            var records = ReadAll();
            var kept = new List<CleanHistoryRecord>();
            var removed = 0;

            foreach (var record in records)
            {
                if (record.TimestampUtc is not null &&
                    DateTimeOffset.TryParse(
                        record.TimestampUtc,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out var timestamp) &&
                    timestamp.UtcDateTime < cutoff)
                {
                    removed++;
                    continue;
                }

                kept.Add(record);
            }

            if (removed == 0)
            {
                return 0;
            }

            var tempPath = FilePath + ".tmp";
            var builder = new StringBuilder();
            foreach (var record in kept)
            {
                builder.Append(JsonSerializer.Serialize(record, LineOptions));
                builder.Append('\n');
            }

            File.WriteAllText(tempPath, builder.ToString(), Utf8NoBom);
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Replace(tempPath, FilePath, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(tempPath, FilePath);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }

            return removed;
        }
    }

    private static string EscapeCsv(string value)
    {
        if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
