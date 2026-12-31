using System.Globalization;
using System.Reflection;
using System.Resources;

namespace WinScrub.Core.Resources;

/// <summary>
/// Access to the compiled localization resources. The neutral resources embedded in
/// WinScrub.Core are English; culture-specific files fall back to English when a key is missing.
/// </summary>
public static partial class Strings
{
    private static readonly ResourceManager Manager = new ResourceManager(
        "WinScrub.Core.Resources.Strings",
        typeof(Strings).GetTypeInfo().Assembly);

    /// <summary>
    /// Returns the localized value of <paramref name="key"/> for the current UI culture.
    /// Throws <see cref="System.ArgumentException"/> when the key is unknown.
    /// </summary>
    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new System.ArgumentException("A resource key is required.", nameof(key));
        }

        var value = Manager.GetString(key, CultureInfo.CurrentUICulture);
        if (value is null)
        {
            throw new System.ArgumentException($"The resource key '{key}' was not found.", nameof(key));
        }

        return value;
    }

    /// <summary>
    /// Returns the localized value of <paramref name="key"/> for <paramref name="culture"/>,
    /// or null when the key is unknown.
    /// </summary>
    public static string? TryGet(string key, CultureInfo? culture)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new System.ArgumentException("A resource key is required.", nameof(key));
        }

        return Manager.GetString(key, culture ?? CultureInfo.CurrentUICulture);
    }
}
