using System;
using System.Globalization;
using System.Resources;
using WinScrub.Core.Resources;

namespace WinScrub.Gui;

/// <summary>
/// Access to the GUI localization resources. The neutral resources embedded in
/// WinScrub.Gui are English; culture-specific files fall back to English when a key is
/// missing. Item-level strings (Item.&lt;id&gt;.Title / .Description) live in
/// WinScrub.Core's resources, so lookups fall through to the Core manager when the GUI
/// manager has no entry.
/// </summary>
public static class UiStrings
{
    private const string ResourceBaseName = "WinScrub.Gui.Resources.Strings";

    private static readonly ResourceManager Manager = new ResourceManager(ResourceBaseName, typeof(UiStrings).Assembly);

    private static readonly ResourceManager CoreManager =
        new ResourceManager("WinScrub.Core.Resources.Strings", typeof(WinScrub.Core.Resources.Strings).Assembly);

    /// <summary>
    /// Returns the localized value of <paramref name="key"/> for the current UI culture.
    /// Throws <see cref="ArgumentException"/> when the key is unknown.
    /// </summary>
    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new ArgumentException("A resource key is required.", nameof(key));
        }

        var value = Manager.GetString(key, CultureInfo.CurrentUICulture)
                    ?? CoreManager.GetString(key, CultureInfo.CurrentUICulture);
        if (value is null)
        {
            throw new ArgumentException($"The resource key '{key}' was not found.", nameof(key));
        }

        return value;
    }

    /// <summary>
    /// Returns the localized value of <paramref name="key"/> for the current UI culture, or
    /// null when the key is unknown.
    /// </summary>
    public static string? TryGet(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        return Manager.GetString(key, CultureInfo.CurrentUICulture)
               ?? CoreManager.GetString(key, CultureInfo.CurrentUICulture);
    }

    /// <summary>
    /// Formats a localized template from the resources.
    /// </summary>
    public static string Format(string key, params object[] args)
    {
        return string.Format(CultureInfo.CurrentCulture, Get(key), args);
    }
}
