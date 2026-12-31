namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using System.Globalization;
using WinScrub.Core.Manifest;
using WinScrub.Core.Resources;

[TestClass]
public sealed class ManifestLoaderTests
{
    private static CleanupManifest LoadDefault() => ManifestLoader.LoadDefault();

    [TestMethod]
    public void DefaultManifest_Loads()
    {
        var manifest = LoadDefault();

        Assert.AreEqual(1, manifest.SchemaVersion);
        Assert.AreEqual(38, manifest.Items.Count);
    }

    [TestMethod]
    public void DefaultManifest_HasUniqueLowerKebabIds()
    {
        var manifest = LoadDefault();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in manifest.Items)
        {
            Assert.IsTrue(ids.Add(item.Id), $"Duplicate id '{item.Id}'.");
            StringAssert.Matches(item.Id, new System.Text.RegularExpressions.Regex("^[a-z0-9]+(-[a-z0-9]+)*$"));
        }
    }

    [TestMethod]
    public void DefaultManifest_EveryTranslationKeyResolvesInEnglish()
    {
        var manifest = LoadDefault();

        foreach (var item in manifest.Items)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(Strings.TryGet(item.TitleKey, CultureInfo.InvariantCulture)),
                $"Missing title for '{item.Id}' ({item.TitleKey}).");
            Assert.IsFalse(string.IsNullOrWhiteSpace(Strings.TryGet(item.DescriptionKey, CultureInfo.InvariantCulture)),
                $"Missing description for '{item.Id}' ({item.DescriptionKey}).");
        }
    }

    [TestMethod]
    public void DefaultManifest_OnlySafeItemsAreSelectedByDefault()
    {
        foreach (var item in LoadDefault().Items)
        {
            if (item.DefaultSelected)
            {
                Assert.AreEqual(CleanupRisk.Safe, item.Risk, $"'{item.Id}' is selected by default but is not safe.");
            }
        }
    }

    [TestMethod]
    public void DefaultManifest_EveryItemHasARisk()
    {
        foreach (var item in LoadDefault().Items)
        {
            Assert.IsTrue(Enum.IsDefined(typeof(CleanupRisk), item.Risk), $"'{item.Id}' has no risk.");
        }
    }

    [TestMethod]
    public void DefaultManifest_CoversEveryHandlerKindInUse()
    {
        var manifest = LoadDefault();
        var handlers = new HashSet<CleanupHandlerKind>();
        foreach (var item in manifest.Items)
        {
            handlers.Add(item.Handler);
            switch (item.Handler)
            {
                case CleanupHandlerKind.Files:
                    Assert.IsInstanceOfType(item.Parameters, typeof(FilesParameters), item.Id);
                    break;
                case CleanupHandlerKind.BrowserCache:
                    Assert.IsInstanceOfType(item.Parameters, typeof(BrowserCacheParameters), item.Id);
                    break;
                case CleanupHandlerKind.Dism:
                    Assert.IsInstanceOfType(item.Parameters, typeof(DismParameters), item.Id);
                    break;
                case CleanupHandlerKind.Powercfg:
                    Assert.IsInstanceOfType(item.Parameters, typeof(PowercfgParameters), item.Id);
                    break;
                default:
                    Assert.IsInstanceOfType(item.Parameters, typeof(NoParameters), item.Id);
                    break;
            }
        }

        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.Files));
        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.BrowserCache));
        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.Dism));
        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.RecycleBin));
        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.Appx));
        Assert.IsTrue(handlers.Contains(CleanupHandlerKind.Powercfg));
    }

    [TestMethod]
    public void FindItem_ReturnsNullForUnknownId()
    {
        Assert.IsNull(LoadDefault().FindItem("no-such-item"));
    }

    [TestMethod]
    public void FindItem_ReturnsItemById()
    {
        var item = LoadDefault().FindItem("recycle-bin");

        Assert.IsNotNull(item);
        Assert.AreEqual(CleanupHandlerKind.RecycleBin, item.Handler);
    }
}
