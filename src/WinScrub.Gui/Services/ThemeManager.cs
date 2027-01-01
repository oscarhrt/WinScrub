using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using WinScrub.Gui.Helpers;

namespace WinScrub.Gui.Services;

/// <summary>
/// Applies the theme from the settings to all windows. Light and dark palettes are
/// merged as application resources; "system" reads the Windows app light/dark setting.
/// </summary>
public static class ThemeManager
{
    public const string SystemTheme = "system";
    public const string LightTheme = "light";
    public const string DarkTheme = "dark";

    private static readonly Uri LightUri = new("Themes/Light.xaml", UriKind.Relative);
    private static readonly Uri DarkUri = new("Themes/Dark.xaml", UriKind.Relative);

    private static string currentEffective = LightTheme;

    /// <summary>
    /// The theme actually applied after the last <see cref="Apply"/> call.
    /// </summary>
    public static string CurrentEffectiveTheme => currentEffective;

    /// <summary>
    /// Applies the requested theme ("system", "light" or "dark") to the application
    /// resources.
    /// </summary>
    public static void Apply(string themeSetting)
    {
        var effective = ResolveEffective(themeSetting);
        var uri = effective == DarkTheme ? DarkUri : LightUri;

        var merged = Application.Current.Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(d => string.Equals(d.Source?.OriginalString, LightUri.OriginalString, StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Source?.OriginalString, DarkUri.OriginalString, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            merged.Remove(existing);
        }

        merged.Insert(0, new ResourceDictionary { Source = uri });
        currentEffective = effective;
    }

    /// <summary>
    /// Resolves "system" to light or dark using the registry AppsUseLightTheme value.
    /// Failures resolve to light.
    /// </summary>
    public static string ResolveEffective(string themeSetting)
    {
        if (string.Equals(themeSetting, DarkTheme, StringComparison.OrdinalIgnoreCase))
        {
            return DarkTheme;
        }

        if (string.Equals(themeSetting, LightTheme, StringComparison.OrdinalIgnoreCase))
        {
            return LightTheme;
        }

        return IsSystemDarkTheme() ? DarkTheme : LightTheme;
    }

    private static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch (Exception)
        {
            // Registry unavailable (for example on Windows 7): fall back to light.
        }

        return false;
    }
}

/// <summary>
/// Applies the UI language from the settings by setting the thread UI culture. Resource
/// fallback turns missing translations into English. Language changes take effect after
/// an application restart (documented behaviour).
/// </summary>
public static class LocalizationManager
{
    private static readonly IReadOnlyList<string> LanguageCodes = new[]
    {
        "system", "en-US", "zh-CN", "zh-TW", "ja", "ko", "de", "fr", "es", "ru", "it", "pt-BR",
    };

    /// <summary>
    /// Applies the language setting ("system" or a culture code). Returns the effective
    /// culture name.
    /// </summary>
    public static string Apply(string languageSetting)
    {
        var cultureName = ResolveEffective(languageSetting);
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            Thread.CurrentThread.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            // Keep number and date formatting independent of the UI language.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        }
        catch (CultureNotFoundException)
        {
            // Unknown code: keep the current culture.
        }

        return cultureName;
    }

    /// <summary>
    /// Resolves the setting to a concrete culture name.
    /// </summary>
    public static string ResolveEffective(string languageSetting)
    {
        if (string.IsNullOrWhiteSpace(languageSetting)
            || string.Equals(languageSetting, "system", StringComparison.OrdinalIgnoreCase)
            || !LanguageCodes.Contains(languageSetting, StringComparer.OrdinalIgnoreCase))
        {
            return CultureInfo.CurrentUICulture.Name;
        }

        return languageSetting;
    }

    /// <summary>
    /// Localized display name for a language code as stored in settings.
    /// </summary>
    public static string DisplayName(string languageSetting)
    {
        if (string.Equals(languageSetting, "system", StringComparison.OrdinalIgnoreCase))
        {
            return UiStrings.Get("Settings.Language.System");
        }

        var key = "Settings.Language." + languageSetting;
        return UiStrings.TryGet(key) ?? languageSetting;
    }
}
