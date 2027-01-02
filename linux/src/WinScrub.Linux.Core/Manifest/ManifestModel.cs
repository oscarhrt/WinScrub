namespace WinScrub.Linux.Core.Manifest;

public enum RiskLevel
{
    Safe,
    Caution,
    Advanced,
}

public static class RiskLevels
{
    public static string ToText(RiskLevel risk) => risk switch
    {
        RiskLevel.Safe => "safe",
        RiskLevel.Caution => "caution",
        RiskLevel.Advanced => "advanced",
        _ => throw new ArgumentOutOfRangeException(nameof(risk)),
    };

    public static RiskLevel Parse(string text) => text switch
    {
        "safe" => RiskLevel.Safe,
        "caution" => RiskLevel.Caution,
        "advanced" => RiskLevel.Advanced,
        _ => throw new ArgumentException($"Unknown risk level '{text}'.", nameof(text)),
    };
}

/// <summary>One filesystem location of a "files" item.</summary>
public sealed record CleanupLocation(
    string Path,
    IReadOnlyList<string> Patterns,
    IReadOnlyList<string> ExcludePatterns,
    IReadOnlyList<string> ExcludeChildren,
    bool Recursive,
    bool DeleteRoot,
    int MinAgeDays);

/// <summary>Handler-specific manifest parameters. Only the fields of the item's handler are used.</summary>
public sealed class CleanupParameters
{
    public IReadOnlyList<CleanupLocation> Locations { get; init; } = [];

    public IReadOnlyList<string> Directories { get; init; } = [];

    public int MinAgeDays { get; init; }

    public string? Action { get; init; }

    public string? Value { get; init; }

    public IReadOnlyList<string> Managers { get; init; } = [];
}

public sealed record CleanupItem(
    string Id,
    string TitleKey,
    string DescriptionKey,
    RiskLevel Risk,
    bool DefaultSelected,
    bool RequiresAdmin,
    string Handler,
    string? ExclusiveGroup,
    CleanupParameters Parameters);

public sealed record CleanupManifest(int SchemaVersion, IReadOnlyList<CleanupItem> Items)
{
    public CleanupItem? FindItem(string id) =>
        Items.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
}

public static class HandlerKinds
{
    public const string Files = "files";
    public const string Trash = "trash";
    public const string Journal = "journal";
    public const string PackageManager = "packageManager";

    public static readonly IReadOnlyList<string> All = [Files, Trash, Journal, PackageManager];
}
