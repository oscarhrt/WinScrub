using WinScrub.Linux.Core.Manifest;

namespace WinScrub.Linux.Core.Engine;

/// <summary>Resolves the selected cleanup items from the CLI selection flags.</summary>
public static class ItemSelection
{
    /// <summary>
    /// Default (no flags) selects the default-selected safe items, --safe selects every
    /// safe item, --all selects every item, --items selects the named items. The flags are
    /// mutually exclusive.
    /// </summary>
    public static IReadOnlyList<CleanupItem> Resolve(CleanupManifest manifest, SelectionOptions options)
    {
        var hasItems = options.ItemIds.Count > 0;
        if (options.All && hasItems)
        {
            throw new CliUsageException("--all and --items cannot be combined.");
        }

        if (options.SafeOnly && options.All)
        {
            throw new CliUsageException("--safe and --all cannot be combined.");
        }

        if (options.SafeOnly && hasItems)
        {
            throw new CliUsageException("--safe and --items cannot be combined.");
        }

        if (options.SafeOnly)
        {
            return manifest.Items.Where(item => item.Risk == RiskLevel.Safe).ToList();
        }

        if (options.All)
        {
            return manifest.Items;
        }

        if (hasItems)
        {
            var items = new List<CleanupItem>();
            foreach (var id in options.ItemIds.Distinct(StringComparer.Ordinal))
            {
                var item = manifest.FindItem(id)
                    ?? throw new CliUsageException($"Unknown item '{id}'. Run 'winscrub list-items' to see valid ids.");
                items.Add(item);
            }

            return items;
        }

        return manifest.Items.Where(item => item.DefaultSelected).ToList();
    }

    public static bool HasRiskyItems(IEnumerable<CleanupItem> items) =>
        items.Any(item => item.Risk != RiskLevel.Safe);
}
