using System;
using System.Collections.Generic;

namespace WinScrub.Core.Manifest;

/// <summary>
/// How risky a cleanup item is. Only <see cref="Safe"/> items may be selected by default.
/// </summary>
public enum CleanupRisk
{
    Safe,
    Caution,
    Advanced,
}

/// <summary>
/// Built-in cleanup handlers implemented by the engine.
/// </summary>
public enum CleanupHandlerKind
{
    Files,
    Dism,
    RecycleBin,
    Appx,
    BrowserCache,
    CustomFolder,
    Powercfg,
}

/// <summary>
/// Which part of the browser profile data a <see cref="CleanupHandlerKind.BrowserCache"/>
/// item removes.
/// </summary>
public enum BrowserCacheTarget
{
    Cache,
    Cookies,
}

/// <summary>
/// Supported browser data providers.
/// </summary>
public enum BrowserProvider
{
    WinInet,
    Chrome,
    Edge,
    Firefox,
}

/// <summary>
/// Supported actions of the <see cref="CleanupHandlerKind.Powercfg"/> handler.
/// </summary>
public enum PowercfgAction
{
    TurnOffHibernation,
}

/// <summary>
/// The validated cleanup item manifest embedded in WinScrub.Core.
/// </summary>
public sealed class CleanupManifest
{
    public CleanupManifest(int schemaVersion, IReadOnlyList<CleanupItem> items)
    {
        SchemaVersion = schemaVersion;
        Items = items ?? throw new ArgumentNullException(nameof(items));
    }

    public int SchemaVersion { get; }

    public IReadOnlyList<CleanupItem> Items { get; }

    /// <summary>
    /// Finds an item by its id, or returns null when no such item exists.
    /// </summary>
    public CleanupItem? FindItem(string id)
    {
        if (id is null)
        {
            throw new ArgumentNullException(nameof(id));
        }

        foreach (var item in Items)
        {
            if (string.Equals(item.Id, id, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }
}

/// <summary>
/// One declarative cleanup item.
/// </summary>
public sealed class CleanupItem
{
    public CleanupItem(
        string id,
        string titleKey,
        string descriptionKey,
        CleanupRisk risk,
        bool defaultSelected,
        bool requiresAdmin,
        CleanupHandlerKind handler,
        string? exclusiveGroup,
        CleanupItemParameters parameters)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        TitleKey = titleKey ?? throw new ArgumentNullException(nameof(titleKey));
        DescriptionKey = descriptionKey ?? throw new ArgumentNullException(nameof(descriptionKey));
        Risk = risk;
        DefaultSelected = defaultSelected;
        RequiresAdmin = requiresAdmin;
        Handler = handler;
        ExclusiveGroup = exclusiveGroup;
        Parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
    }

    public string Id { get; }

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public CleanupRisk Risk { get; }

    public bool DefaultSelected { get; }

    public bool RequiresAdmin { get; }

    public CleanupHandlerKind Handler { get; }

    /// <summary>
    /// Name of the overlap group, or null when the item does not overlap another item.
    /// Items in one group may all be selected; the scan deduplicates shared paths.
    /// </summary>
    public string? ExclusiveGroup { get; }

    public CleanupItemParameters Parameters { get; }
}

/// <summary>
/// Base type for handler-specific parameter objects.
/// </summary>
public abstract class CleanupItemParameters
{
}

/// <summary>
/// Parameters of the <see cref="CleanupHandlerKind.Files"/> handler.
/// </summary>
public sealed class FilesParameters : CleanupItemParameters
{
    public FilesParameters(string? locator, IReadOnlyList<CleanupLocation> locations)
    {
        Locator = locator;
        Locations = locations ?? throw new ArgumentNullException(nameof(locations));
    }

    /// <summary>
    /// Optional path locator, for example <c>steam</c>. When set, each location path is
    /// relative to the root the locator resolves to.
    /// </summary>
    public string? Locator { get; }

    public IReadOnlyList<CleanupLocation> Locations { get; }
}

/// <summary>
/// One directory the files handler enumerates.
/// </summary>
public sealed class CleanupLocation
{
    public CleanupLocation(
        string path,
        IReadOnlyList<string> patterns,
        IReadOnlyList<string> excludePatterns,
        bool recursive,
        bool deleteRoot)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        Patterns = patterns ?? throw new ArgumentNullException(nameof(patterns));
        ExcludePatterns = excludePatterns ?? throw new ArgumentNullException(nameof(excludePatterns));
        Recursive = recursive;
        DeleteRoot = deleteRoot;
    }

    /// <summary>
    /// Path template using the variables in <see cref="PathTemplate.AllowedVariables"/>,
    /// or a path relative to the locator root when the item has a locator.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// File name patterns such as <c>*.dmp</c> or <c>thumbcache_*.db</c>. An empty list
    /// means every file below the directory.
    /// </summary>
    public IReadOnlyList<string> Patterns { get; }

    /// <summary>
    /// File name patterns that are never counted or deleted, for example <c>*.vhdx</c>.
    /// </summary>
    public IReadOnlyList<string> ExcludePatterns { get; }

    /// <summary>
    /// Whether subdirectories are enumerated. Defaults to true in the manifest.
    /// </summary>
    public bool Recursive { get; }

    /// <summary>
    /// Whether the location's root directory itself is removed after its contents.
    /// Used for a whole folder such as Windows.old.
    /// </summary>
    public bool DeleteRoot { get; }
}

/// <summary>
/// Parameters of the <see cref="CleanupHandlerKind.Dism"/> handler.
/// </summary>
public sealed class DismParameters : CleanupItemParameters
{
    public DismParameters(bool resetBase)
    {
        ResetBase = resetBase;
    }

    public bool ResetBase { get; }
}

/// <summary>
/// Parameters of the <see cref="CleanupHandlerKind.BrowserCache"/> handler.
/// </summary>
public sealed class BrowserCacheParameters : CleanupItemParameters
{
    public BrowserCacheParameters(IReadOnlyList<BrowserProvider> providers, BrowserCacheTarget target)
    {
        Providers = providers ?? throw new ArgumentNullException(nameof(providers));
        Target = target;
    }

    public IReadOnlyList<BrowserProvider> Providers { get; }

    public BrowserCacheTarget Target { get; }
}

/// <summary>
/// Parameters of the <see cref="CleanupHandlerKind.Powercfg"/> handler.
/// </summary>
public sealed class PowercfgParameters : CleanupItemParameters
{
    public PowercfgParameters(PowercfgAction action)
    {
        Action = action;
    }

    public PowercfgAction Action { get; }
}

/// <summary>
/// Parameters of handlers that take none (appx, recycleBin, customFolder).
/// </summary>
public sealed class NoParameters : CleanupItemParameters
{
    public static NoParameters Instance { get; } = new NoParameters();

    private NoParameters()
    {
    }
}
