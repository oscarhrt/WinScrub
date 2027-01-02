using WinScrub.Linux.Core;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Engine;

namespace WinScrub.Linux.Tests;

public class SelectionTests
{
    private static readonly CleanupManifest Manifest = ManifestLoader.LoadDefault();

    [Fact]
    public void Default_selection_uses_default_selected_items()
    {
        var selected = ItemSelection.Resolve(Manifest, new SelectionOptions(false, false, []));

        Assert.NotEmpty(selected);
        Assert.All(selected, item => Assert.True(item.DefaultSelected));
        Assert.All(selected, item => Assert.Equal(RiskLevel.Safe, item.Risk));
    }

    [Fact]
    public void Safe_selects_every_safe_item()
    {
        var selected = ItemSelection.Resolve(Manifest, new SelectionOptions(true, false, []));

        Assert.All(selected, item => Assert.Equal(RiskLevel.Safe, item.Risk));
        Assert.Equal(Manifest.Items.Count(item => item.Risk == RiskLevel.Safe), selected.Count);
    }

    [Fact]
    public void All_selects_every_item()
    {
        var selected = ItemSelection.Resolve(Manifest, new SelectionOptions(false, true, []));

        Assert.Equal(Manifest.Items.Count, selected.Count);
    }

    [Fact]
    public void Items_selects_the_named_items()
    {
        var selected = ItemSelection.Resolve(Manifest, new SelectionOptions(false, false, ["trash", "user-cache"]));

        Assert.Equal(2, selected.Count);
        Assert.Contains(selected, item => item.Id == "trash");
        Assert.Contains(selected, item => item.Id == "user-cache");
    }

    [Fact]
    public void Unknown_item_is_rejected()
    {
        var exception = Assert.Throws<CliUsageException>(
            () => ItemSelection.Resolve(Manifest, new SelectionOptions(false, false, ["missing"])));
        Assert.Contains("Unknown item 'missing'", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void Conflicting_selection_flags_are_rejected(bool safe, bool all, bool items)
    {
        var ids = items ? ["trash"] : new List<string>();
        Assert.Throws<CliUsageException>(() => ItemSelection.Resolve(Manifest, new SelectionOptions(safe, all, ids)));
    }

    [Fact]
    public void Risky_detection_sees_caution_and_advanced_items()
    {
        var all = ItemSelection.Resolve(Manifest, new SelectionOptions(false, true, []));
        var safe = ItemSelection.Resolve(Manifest, new SelectionOptions(true, false, []));

        Assert.True(ItemSelection.HasRiskyItems(all));
        Assert.False(ItemSelection.HasRiskyItems(safe));
    }
}
