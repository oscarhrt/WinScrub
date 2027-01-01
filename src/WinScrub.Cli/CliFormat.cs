using System;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Manifest;

namespace WinScrub.Cli;

/// <summary>
/// Text and JSON formatting helpers shared by the CLI commands.
/// </summary>
internal static class CliFormat
{
    /// <summary>
    /// JSON options used for every <c>--json</c> document: camelCase names, indented
    /// output, null-valued properties omitted, and non-ASCII text kept as-is.
    /// </summary>
    public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Formats a byte count in a human-readable unit, for example <c>1.23 GB</c>.
    /// </summary>
    public static string FormatBytes(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes < 1024)
        {
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        double value = bytes;
        var units = new[] { "KB", "MB", "GB", "TB", "PB" };
        var index = -1;
        while (value >= 1024 && index < units.Length - 1)
        {
            value /= 1024;
            index++;
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + units[index];
    }

    /// <summary>
    /// Formats a byte count as the human-readable value followed by the exact number of
    /// bytes: <c>1.23 GB (1322458112 bytes)</c>.
    /// </summary>
    public static string Bytes(long bytes)
    {
        return FormatBytes(bytes) + " (" + bytes.ToString(CultureInfo.InvariantCulture) + " bytes)";
    }

    /// <summary>
    /// Formats a file count with the correct singular or plural noun.
    /// </summary>
    public static string Files(long count)
    {
        return count == 1
            ? "1 file"
            : count.ToString(CultureInfo.InvariantCulture) + " files";
    }

    /// <summary>
    /// Lowercase JSON text for a cleanup risk such as <c>safe</c>.
    /// </summary>
    public static string RiskText(CleanupRisk risk)
    {
        switch (risk)
        {
            case CleanupRisk.Safe:
                return "safe";
            case CleanupRisk.Caution:
                return "caution";
            case CleanupRisk.Advanced:
                return "advanced";
            default:
                return risk.ToString().ToLowerInvariant();
        }
    }

    /// <summary>
    /// camelCase JSON text for a handler kind such as <c>browserCache</c>.
    /// </summary>
    public static string HandlerText(CleanupHandlerKind handler)
    {
        switch (handler)
        {
            case CleanupHandlerKind.Files:
                return "files";
            case CleanupHandlerKind.Dism:
                return "dism";
            case CleanupHandlerKind.RecycleBin:
                return "recycleBin";
            case CleanupHandlerKind.Appx:
                return "appx";
            case CleanupHandlerKind.BrowserCache:
                return "browserCache";
            case CleanupHandlerKind.CustomFolder:
                return "customFolder";
            case CleanupHandlerKind.Powercfg:
                return "powercfg";
            default:
                return handler.ToString();
        }
    }

    /// <summary>
    /// Lowercase text used in history records for a cleaned file's outcome.
    /// </summary>
    public static string CleanFileStatusText(CleanFileStatus status)
    {
        switch (status)
        {
            case CleanFileStatus.Deleted:
                return "deleted";
            case CleanFileStatus.Skipped:
                return "skipped";
            case CleanFileStatus.Failed:
                return "failed";
            default:
                return status.ToString().ToLowerInvariant();
        }
    }
}
