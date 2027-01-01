namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using WinScrub.Core.Resources;

[TestClass]
public sealed class LocalizationTests
{
    private static readonly string[] Cultures =
    {
        "zh-CN", "zh-TW", "ja", "ko", "de", "fr", "es", "ru", "it", "pt-BR",
    };

    [TestMethod]
    public void Core_EveryCultureHasTheSameKeysAsEnglish()
    {
        var english = ReadResxValues(CoreResourcePath("Strings.resx"));

        Assert.AreEqual(76, english.Count, "The Core English resource is expected to hold 76 keys (2 per manifest item).");

        foreach (var culture in Cultures)
        {
            var localized = ReadResxValues(CoreResourcePath($"Strings.{culture}.resx"));

            AssertKeysEqual(english, localized, $"Core Strings.{culture}.resx");
        }
    }

    [TestMethod]
    public void Core_EveryCultureValueIsNonEmpty()
    {
        foreach (var culture in Cultures)
        {
            var values = ReadResxValues(CoreResourcePath($"Strings.{culture}.resx"));

            Assert.AreEqual(76, values.Count, $"Core Strings.{culture}.resx key count.");

            foreach (var pair in values)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(pair.Value),
                    $"Core Strings.{culture}.resx has an empty value for '{pair.Key}'.");
            }
        }
    }

    [TestMethod]
    public void Core_TryGet_ReturnsLocalizedText()
    {
        const string key = "Item.windows-update-cache.Title";
        var english = Strings.TryGet(key, CultureInfo.InvariantCulture);

        Assert.IsFalse(string.IsNullOrWhiteSpace(english), "English base value must resolve.");

        foreach (var culture in Cultures)
        {
            var localized = Strings.TryGet(key, CultureInfo.GetCultureInfo(culture));

            Assert.IsFalse(string.IsNullOrWhiteSpace(localized), $"No localized value for '{culture}'.");
            Assert.AreNotEqual(english, localized,
                $"Strings.TryGet('{key}', '{culture}') returned the English value; the satellite resource was not loaded.");
        }
    }

    [TestMethod]
    public void Core_TryGet_MatchesTheCultureResourceForEveryKey()
    {
        var english = ReadResxValues(CoreResourcePath("Strings.resx"));

        foreach (var culture in Cultures)
        {
            var expected = ReadResxValues(CoreResourcePath($"Strings.{culture}.resx"));
            var info = CultureInfo.GetCultureInfo(culture);

            foreach (var key in english.Keys)
            {
                var value = Strings.TryGet(key, info);

                Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"Strings.TryGet returned null for '{key}' ({culture}).");
                Assert.AreEqual(expected[key], value,
                    $"Strings.TryGet('{key}', '{culture}') did not return the value from Strings.{culture}.resx.");
            }
        }
    }

    [TestMethod]
    public void Gui_EveryCultureHasTheSameKeysAsEnglish()
    {
        var guiDirectory = FindGuiResourceDirectory();

        if (guiDirectory is null)
        {
            return;
        }

        var english = ReadResxValues(Path.Combine(guiDirectory, "Strings.resx"));

        foreach (var culture in Cultures)
        {
            var localized = ReadResxValues(Path.Combine(guiDirectory, $"Strings.{culture}.resx"));

            AssertKeysEqual(english, localized, $"GUI Strings.{culture}.resx");
        }
    }

    [TestMethod]
    public void Gui_EveryCultureValueIsNonEmpty()
    {
        var guiDirectory = FindGuiResourceDirectory();

        if (guiDirectory is null)
        {
            return;
        }

        foreach (var culture in Cultures)
        {
            var values = ReadResxValues(Path.Combine(guiDirectory, $"Strings.{culture}.resx"));

            foreach (var pair in values)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(pair.Value),
                    $"GUI Strings.{culture}.resx has an empty value for '{pair.Key}'.");
            }
        }
    }

    private static string? FindGuiResourceDirectory()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "src", "WinScrub.Gui", "Resources");
                if (File.Exists(Path.Combine(candidate, "Strings.resx")))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static string CoreResourcePath(string fileName)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "src", "WinScrub.Core", "Resources", fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        Assert.Fail($"Could not locate src/WinScrub.Core/Resources/{fileName} above AppContext.BaseDirectory.");
        throw new InvalidOperationException();
    }

    private static Dictionary<string, string> ReadResxValues(string path)
    {
        var document = XDocument.Load(path);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var data in document.Root!.Elements("data"))
        {
            var name = (string?)data.Attribute("name");
            var value = data.Element("value")?.Value ?? string.Empty;

            Assert.IsNotNull(name, $"A <data> element in '{path}' has no name.");
            Assert.IsFalse(values.ContainsKey(name!), $"Duplicate key '{name}' in '{path}'.");
            values.Add(name!, value);
        }

        return values;
    }

    private static void AssertKeysEqual(
        IReadOnlyDictionary<string, string> english,
        IReadOnlyDictionary<string, string> localized,
        string what)
    {
        var missing = english.Keys.Where(key => !localized.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
        var extra = localized.Keys.Where(key => !english.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();

        Assert.AreEqual(0, missing.Count, $"{what} is missing keys: {string.Join(", ", missing)}");
        Assert.AreEqual(0, extra.Count, $"{what} has unexpected keys: {string.Join(", ", extra)}");
        Assert.AreEqual(english.Count, localized.Count, $"{what} key count.");
    }
}
