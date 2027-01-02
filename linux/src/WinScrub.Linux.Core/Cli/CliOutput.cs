using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Resources;

namespace WinScrub.Linux.Core.Cli;

/// <summary>Human-readable formatting helpers for the CLI.</summary>
public static class CliFormat
{
    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        string[] units = ["KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        var unit = -1;
        do
        {
            value /= 1024;
            unit++;
        }
        while (value >= 1024 && unit < units.Length - 1);

        return string.Create(CultureInfo.InvariantCulture, $"{value:0.##} {units[unit]}");
    }

    public static string RiskText(RiskLevel risk) => RiskLevels.ToText(risk);

    public static string HandlerText(string handler) => handler switch
    {
        HandlerKinds.Files => "files",
        HandlerKinds.Trash => "trash",
        HandlerKinds.Journal => "journal",
        _ => handler,
    };

    public static string ItemTitle(string id) => Strings.ItemTitle(id);

    public static string ItemDescription(string id) => Strings.ItemDescription(id);

    public static string FileStatusText(string status) => status switch
    {
        FileStatuses.Deleted => "deleted",
        FileStatuses.WouldDelete => "would delete",
        FileStatuses.Skipped => "skipped",
        FileStatuses.Failed => "failed",
        _ => status,
    };
}

/// <summary>JSON output contracts. Property names are camelCase and stable for scripts.</summary>
public static class CliJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static readonly JsonSerializerOptions LineOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string Serialize(object value) => JsonSerializer.Serialize(value, Options);

    public static string SerializeLine(object value) => JsonSerializer.Serialize(value, LineOptions);
}

public sealed record ScanJson(
    [property: JsonPropertyName("timestampUtc")] string TimestampUtc,
    [property: JsonPropertyName("isRoot")] bool IsRoot,
    [property: JsonPropertyName("totalReclaimableBytes")] long TotalReclaimableBytes,
    [property: JsonPropertyName("totalFileCount")] int TotalFileCount,
    [property: JsonPropertyName("items")] IReadOnlyList<ScanItemJson> Items);

public sealed record ScanItemJson(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("risk")] string Risk,
    [property: JsonPropertyName("requiresAdmin")] bool RequiresAdmin,
    [property: JsonPropertyName("reclaimableBytes")] long ReclaimableBytes,
    [property: JsonPropertyName("fileCount")] int FileCount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("note")] string? Note);

public sealed record CleanJson(
    [property: JsonPropertyName("runId")] string RunId,
    [property: JsonPropertyName("timestampUtc")] string TimestampUtc,
    [property: JsonPropertyName("dryRun")] bool DryRun,
    [property: JsonPropertyName("isRoot")] bool IsRoot,
    [property: JsonPropertyName("totalBytesCleaned")] long TotalBytesCleaned,
    [property: JsonPropertyName("totalFilesCleaned")] int TotalFilesCleaned,
    [property: JsonPropertyName("totalFilesSkipped")] int TotalFilesSkipped,
    [property: JsonPropertyName("totalFilesFailed")] int TotalFilesFailed,
    [property: JsonPropertyName("items")] IReadOnlyList<CleanItemJson> Items);

public sealed record CleanItemJson(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("risk")] string Risk,
    [property: JsonPropertyName("requiresAdmin")] bool RequiresAdmin,
    [property: JsonPropertyName("bytesCleaned")] long BytesCleaned,
    [property: JsonPropertyName("filesCleaned")] int FilesCleaned,
    [property: JsonPropertyName("filesSkipped")] int FilesSkipped,
    [property: JsonPropertyName("filesFailed")] int FilesFailed,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("files")] IReadOnlyList<FileJson> Files);

public sealed record FileJson(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("bytes")] long Bytes,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("reason")] string Reason);

public sealed record ItemListJson(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("risk")] string Risk,
    [property: JsonPropertyName("defaultSelected")] bool DefaultSelected,
    [property: JsonPropertyName("requiresAdmin")] bool RequiresAdmin,
    [property: JsonPropertyName("handler")] string Handler,
    [property: JsonPropertyName("exclusiveGroup")] string? ExclusiveGroup,
    [property: JsonPropertyName("parameters")] object Parameters);

public static class CliJsonMapper
{
    public static ScanJson Map(ScanResult result)
    {
        return new ScanJson(
            result.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            result.IsRoot,
            result.TotalReclaimableBytes,
            result.TotalFileCount,
            result.Items.Select(item => new ScanItemJson(
                item.ItemId,
                item.Title,
                CliFormat.RiskText(item.Risk),
                item.RequiresAdmin,
                item.ReclaimableBytes,
                item.FileCount,
                item.Status,
                item.Note)).ToList());
    }

    public static CleanJson Map(CleanResult result)
    {
        return new CleanJson(
            result.RunId,
            result.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            result.DryRun,
            result.IsRoot,
            result.TotalBytesCleaned,
            result.TotalFilesCleaned,
            result.TotalFilesSkipped,
            result.TotalFilesFailed,
            result.Items.Select(item => new CleanItemJson(
                item.ItemId,
                item.Title,
                CliFormat.RiskText(item.Risk),
                item.RequiresAdmin,
                item.BytesCleaned,
                item.FilesCleaned,
                item.FilesSkipped,
                item.FilesFailed,
                item.Status,
                item.Note,
                item.Files.Select(file => new FileJson(file.Path, file.Bytes, file.Status, file.Reason)).ToList())).ToList());
    }
}
