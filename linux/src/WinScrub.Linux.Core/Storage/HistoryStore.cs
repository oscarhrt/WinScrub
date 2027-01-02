using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;

namespace WinScrub.Linux.Core.Storage;

/// <summary>One file handled during a clean run, as stored in history.jsonl.</summary>
public sealed record HistoryFileEntry(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("bytes")] long Bytes,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("reason")] string Reason);

public sealed record HistoryItemEntry(
    [property: JsonPropertyName("itemId")] string ItemId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("risk")] string Risk,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("bytes")] long Bytes,
    [property: JsonPropertyName("filesCleaned")] int FilesCleaned,
    [property: JsonPropertyName("filesSkipped")] int FilesSkipped,
    [property: JsonPropertyName("filesFailed")] int FilesFailed,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("files")] IReadOnlyList<HistoryFileEntry> Files);

/// <summary>One clean run. history.jsonl holds one such record per line.</summary>
public sealed record HistoryRecord(
    [property: JsonPropertyName("runId")] string RunId,
    [property: JsonPropertyName("timestampUtc")] string TimestampUtc,
    [property: JsonPropertyName("command")] string Command,
    [property: JsonPropertyName("dryRun")] bool DryRun,
    [property: JsonPropertyName("isRoot")] bool IsRoot,
    [property: JsonPropertyName("bytesCleaned")] long BytesCleaned,
    [property: JsonPropertyName("filesCleaned")] int FilesCleaned,
    [property: JsonPropertyName("filesSkipped")] int FilesSkipped,
    [property: JsonPropertyName("filesFailed")] int FilesFailed,
    [property: JsonPropertyName("items")] IReadOnlyList<HistoryItemEntry> Items)
{
    public static HistoryRecord FromCleanResult(CleanResult result, string command)
    {
        var items = result.Items.Select(item => new HistoryItemEntry(
            item.ItemId,
            item.Title,
            RiskLevels.ToText(item.Risk),
            item.Status,
            item.BytesCleaned,
            item.FilesCleaned,
            item.FilesSkipped,
            item.FilesFailed,
            item.Note,
            item.Files.Select(file => new HistoryFileEntry(file.Path, file.Bytes, file.Status, file.Reason)).ToList())).ToList();

        return new HistoryRecord(
            result.RunId,
            result.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            command,
            result.DryRun,
            result.IsRoot,
            result.TotalBytesCleaned,
            result.TotalFilesCleaned,
            result.TotalFilesSkipped,
            result.TotalFilesFailed,
            items);
    }
}

/// <summary>Append-only JSON Lines history store.</summary>
public sealed class HistoryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly string _path;

    public HistoryStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    public void Append(HistoryRecord record)
    {
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var line = JsonSerializer.Serialize(record, SerializerOptions);
        using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(line);
        writer.Write('\n');
    }

    public IReadOnlyList<HistoryRecord> ReadAll()
    {
        var records = new List<HistoryRecord>();
        if (!File.Exists(_path))
        {
            return records;
        }

        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var record = JsonSerializer.Deserialize<HistoryRecord>(line, SerializerOptions);
                if (record is not null &&
                    !string.IsNullOrEmpty(record.RunId) &&
                    !string.IsNullOrEmpty(record.TimestampUtc))
                {
                    records.Add(record);
                }
            }
            catch (JsonException)
            {
                // A malformed line must not hide the rest of the history.
            }
        }

        return records;
    }

    /// <summary>Keeps the newest <paramref name="maxRuns"/> records when maxRuns &gt; 0.</summary>
    public int Prune(int maxRuns)
    {
        if (maxRuns <= 0)
        {
            return 0;
        }

        var records = ReadAll();
        if (records.Count <= maxRuns)
        {
            return 0;
        }

        var kept = records.Skip(records.Count - maxRuns).ToList();
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllLines(temp, kept.Select(record => JsonSerializer.Serialize(record, SerializerOptions)), new UTF8Encoding(false));
            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        return records.Count - kept.Count;
    }
}
