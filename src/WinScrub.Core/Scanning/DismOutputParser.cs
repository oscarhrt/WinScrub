using System;
using System.Text.RegularExpressions;

namespace WinScrub.Core.Scanning;

/// <summary>
/// Parses DISM /AnalyzeComponentStore output.
/// </summary>
public static class DismOutputParser
{
    // Regex patterns for English and Chinese output
    private static readonly Regex BackupsPatternEn = new(@"Backups and Disabled Features\s*:\s*([\d,.]+)\s*(KB|MB|GB|TB|bytes?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CachePatternEn = new(@"Cache and Temporary Data\s*:\s*([\d,.]+)\s*(KB|MB|GB|TB|bytes?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BackupsPatternZh = new(@"备份和已禁用的功能\s*[:：]\s*([\d,.]+)\s*(KB|MB|GB|TB|字节?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CachePatternZh = new(@"缓存和临时数据\s*[:：]\s*([\d,.]+)\s*(KB|MB|GB|TB|字节?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Parses the output of `dism /Online /Cleanup-Image /AnalyzeComponentStore`.
    /// Returns (backupsSize, cacheSize) in bytes.
    /// </summary>
    public static (long BackupsSize, long CacheSize) ParseAnalyzeComponentStore(string output)
    {
        if (string.IsNullOrEmpty(output))
        {
            return (0, 0);
        }

        long backups = ParseSize(output, BackupsPatternEn, BackupsPatternZh);
        long cache = ParseSize(output, CachePatternEn, CachePatternZh);

        return (backups, cache);
    }

    private static long ParseSize(string output, Regex patternEn, Regex patternZh)
    {
        var match = patternEn.Match(output);
        if (!match.Success)
        {
            match = patternZh.Match(output);
        }

        if (!match.Success)
        {
            return 0;
        }

        var valueStr = match.Groups[1].Value.Replace(",", "");
        if (!double.TryParse(valueStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return 0;
        }

        var unit = match.Groups[2].Value.ToLowerInvariant();
        return unit switch
        {
            "kb" => (long)(value * 1024),
            "mb" => (long)(value * 1024 * 1024),
            "gb" => (long)(value * 1024 * 1024 * 1024),
            "tb" => (long)(value * 1024L * 1024 * 1024 * 1024),
            "bytes" or "字节" or "byte" => (long)value,
            _ => (long)value, // Default to bytes if unknown
        };
    }
}