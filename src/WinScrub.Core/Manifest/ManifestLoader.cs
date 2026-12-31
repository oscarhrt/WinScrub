using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WinScrub.Core.Manifest;

/// <summary>
/// Raised when the cleanup item manifest is malformed. <see cref="Errors"/> lists every
/// problem found, one message per line.
/// </summary>
#if NET48
[Serializable]
#endif
public sealed class ManifestValidationException : Exception
{
    public ManifestValidationException(IReadOnlyList<string> errors)
        : base("The cleanup item manifest is invalid:" + Environment.NewLine + string.Join(Environment.NewLine, errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>
/// Loads and validates the embedded <c>cleanup-items.json</c> manifest.
/// </summary>
public static class ManifestLoader
{
    private const int SupportedSchemaVersion = 1;

    private static readonly JsonDocumentOptions DocumentOptions = new JsonDocumentOptions
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 32,
    };

    private static readonly string[] ItemProperties =
    {
        "id", "titleKey", "descriptionKey", "risk", "defaultSelected", "requiresAdmin",
        "handler", "exclusiveGroup", "parameters",
    };

    private static readonly string[] FilesParametersProperties = { "locator", "locations" };
    private static readonly string[] LocationProperties =
    {
        "path", "patterns", "excludePatterns", "recursive", "deleteRoot",
    };
    private static readonly string[] DismParametersProperties = { "resetBase" };
    private static readonly string[] BrowserCacheParametersProperties = { "providers", "target" };
    private static readonly string[] PowercfgParametersProperties = { "action" };

    /// <summary>
    /// Loads the manifest embedded in WinScrub.Core.
    /// </summary>
    public static CleanupManifest LoadDefault()
    {
        var assembly = typeof(ManifestLoader).Assembly;
        using var stream = assembly.GetManifestResourceStream(DefaultResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{DefaultResourceName}' was not found.");

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Load(reader.ReadToEnd());
    }

    /// <summary>
    /// Name of the embedded manifest resource.
    /// </summary>
    public const string DefaultResourceName = "WinScrub.Core.Manifest.cleanup-items.json";

    /// <summary>
    /// Parses and validates a manifest document. Throws
    /// <see cref="ManifestValidationException"/> when it is malformed.
    /// </summary>
    public static CleanupManifest Load(string json)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        var errors = new List<string>();
        CleanupManifest? manifest;

        try
        {
            using var document = JsonDocument.Parse(json, DocumentOptions);
            manifest = ParseManifest(document.RootElement, errors);
        }
        catch (JsonException ex)
        {
            throw new ManifestValidationException(new[] { "The manifest is not valid JSON: " + ex.Message });
        }

        if (errors.Count > 0 || manifest is null)
        {
            throw new ManifestValidationException(errors.Count > 0 ? errors : new[] { "The manifest is empty." });
        }

        return manifest;
    }

    private static CleanupManifest? ParseManifest(JsonElement root, List<string> errors)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            errors.Add("The manifest root must be a JSON object.");
            return null;
        }

        CheckProperties(root, "manifest", new[] { "schemaVersion", "items" }, errors);

        var schemaVersion = 0;
        if (!root.TryGetProperty("schemaVersion", out var versionElement) ||
            versionElement.ValueKind != JsonValueKind.Number ||
            !versionElement.TryGetInt32(out schemaVersion))
        {
            errors.Add("manifest.schemaVersion must be an integer.");
        }
        else if (schemaVersion != SupportedSchemaVersion)
        {
            errors.Add($"manifest.schemaVersion {schemaVersion} is not supported; expected {SupportedSchemaVersion}.");
        }

        var items = new List<CleanupItem>();
        if (!root.TryGetProperty("items", out var itemsElement) ||
            itemsElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add("manifest.items must be an array.");
        }
        else if (itemsElement.GetArrayLength() == 0)
        {
            errors.Add("manifest.items must not be empty.");
        }
        else
        {
            var index = 0;
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var itemElement in itemsElement.EnumerateArray())
            {
                var item = ParseItem(itemElement, index, errors);
                if (item is not null)
                {
                    if (!seenIds.Add(item.Id))
                    {
                        errors.Add($"items[{index}]: duplicate id '{item.Id}'.");
                    }

                    items.Add(item);
                }

                index++;
            }
        }

        return new CleanupManifest(schemaVersion, items);
    }

    private static CleanupItem? ParseItem(JsonElement element, int index, List<string> errors)
    {
        var where = $"items[{index}]";
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: each item must be an object.");
            return null;
        }

        CheckProperties(element, where, ItemProperties, errors);

        var id = RequiredString(element, "id", where, errors);
        if (id is not null)
        {
            where = $"{where} ('{id}')";
            if (!IsLowerKebab(id))
            {
                errors.Add($"{where}: id must be lower-kebab-case.");
            }
        }

        var titleKey = RequiredString(element, "titleKey", where, errors);
        var descriptionKey = RequiredString(element, "descriptionKey", where, errors);
        var risk = ParseRisk(element, where, errors);
        var defaultSelected = OptionalBool(element, "defaultSelected", false, where, errors);
        var requiresAdmin = OptionalBool(element, "requiresAdmin", false, where, errors);
        var handler = ParseHandler(element, where, errors);
        var exclusiveGroup = OptionalString(element, "exclusiveGroup", where, errors);
        if (exclusiveGroup is not null && !IsLowerKebab(exclusiveGroup))
        {
            errors.Add($"{where}: exclusiveGroup must be lower-kebab-case.");
        }

        if (defaultSelected && risk != CleanupRisk.Safe)
        {
            errors.Add($"{where}: only safe items may be selected by default.");
        }

        CleanupItemParameters parameters = NoParameters.Instance;
        if (!element.TryGetProperty("parameters", out var parametersElement))
        {
            if (handler is not null)
            {
                errors.Add($"{where}: parameters is required.");
            }
        }
        else if (handler is not null)
        {
            parameters = ParseParameters(handler.Value, parametersElement, where, errors);
        }

        if (id is null || titleKey is null || descriptionKey is null || risk is null || handler is null)
        {
            return null;
        }

        return new CleanupItem(
            id,
            titleKey,
            descriptionKey,
            risk.Value,
            defaultSelected,
            requiresAdmin,
            handler.Value,
            exclusiveGroup,
            parameters);
    }

    private static CleanupItemParameters ParseParameters(
        CleanupHandlerKind handler, JsonElement element, string where, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: parameters must be an object.");
            return NoParameters.Instance;
        }

        return handler switch
        {
            CleanupHandlerKind.Files => ParseFilesParameters(element, where, errors),
            CleanupHandlerKind.Dism => ParseDismParameters(element, where, errors),
            CleanupHandlerKind.BrowserCache => ParseBrowserCacheParameters(element, where, errors),
            CleanupHandlerKind.Powercfg => ParsePowercfgParameters(element, where, errors),
            CleanupHandlerKind.Appx or CleanupHandlerKind.RecycleBin or CleanupHandlerKind.CustomFolder
                => ParseEmptyParameters(element, where, errors),
            _ => NoParameters.Instance,
        };
    }

    private static CleanupItemParameters ParseFilesParameters(JsonElement element, string where, List<string> errors)
    {
        CheckProperties(element, where + ".parameters", FilesParametersProperties, errors);

        string? locator = null;
        if (element.TryGetProperty("locator", out var locatorElement))
        {
            if (locatorElement.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{where}: parameters.locator must be a string.");
            }
            else
            {
                locator = locatorElement.GetString();
                if (!string.Equals(locator, "steam", StringComparison.Ordinal))
                {
                    errors.Add($"{where}: parameters.locator '{locator}' is not supported.");
                }
            }
        }

        var locations = new List<CleanupLocation>();
        if (!element.TryGetProperty("locations", out var locationsElement) ||
            locationsElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{where}: parameters.locations must be an array.");
        }
        else if (locationsElement.GetArrayLength() == 0)
        {
            errors.Add($"{where}: parameters.locations must not be empty.");
        }
        else
        {
            var index = 0;
            foreach (var locationElement in locationsElement.EnumerateArray())
            {
                var location = ParseLocation(locationElement, where + $".locations[{index}]", locator is not null, errors);
                if (location is not null)
                {
                    locations.Add(location);
                }

                index++;
            }
        }

        return new FilesParameters(locator, locations);
    }

    private static CleanupLocation? ParseLocation(
        JsonElement element, string where, bool locatorRelative, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: a location must be an object.");
            return null;
        }

        CheckProperties(element, where, LocationProperties, errors);

        var path = RequiredString(element, "path", where, errors);
        var pathProblem = path is null ? null : PathTemplate.Validate(path, locatorRelative);
        if (pathProblem is not null)
        {
            errors.Add($"{where}: {pathProblem}.");
        }

        var patterns = StringArray(element, "patterns", where, errors);
        var excludePatterns = StringArray(element, "excludePatterns", where, errors);
        foreach (var pattern in patterns.Concat(excludePatterns))
        {
            if (pattern.Length == 0 || pattern.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || pattern.Contains(".."))
            {
                errors.Add($"{where}: pattern '{pattern}' must be a file name pattern without directory separators.");
            }
        }

        var recursive = OptionalBool(element, "recursive", true, where, errors);
        var deleteRoot = OptionalBool(element, "deleteRoot", false, where, errors);

        if (deleteRoot && patterns.Count > 0)
        {
            errors.Add($"{where}: deleteRoot cannot be combined with patterns.");
        }

        if (path is null)
        {
            return null;
        }

        return new CleanupLocation(path, patterns, excludePatterns, recursive, deleteRoot);
    }

    private static CleanupItemParameters ParseDismParameters(JsonElement element, string where, List<string> errors)
    {
        CheckProperties(element, where + ".parameters", DismParametersProperties, errors);
        var resetBase = OptionalBool(element, "resetBase", false, where, errors);
        return new DismParameters(resetBase);
    }

    private static CleanupItemParameters ParseBrowserCacheParameters(
        JsonElement element, string where, List<string> errors)
    {
        CheckProperties(element, where + ".parameters", BrowserCacheParametersProperties, errors);

        var providers = new List<BrowserProvider>();
        if (!element.TryGetProperty("providers", out var providersElement) ||
            providersElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{where}: parameters.providers must be an array.");
        }
        else if (providersElement.GetArrayLength() == 0)
        {
            errors.Add($"{where}: parameters.providers must not be empty.");
        }
        else
        {
            foreach (var providerElement in providersElement.EnumerateArray())
            {
                var name = providerElement.ValueKind == JsonValueKind.String
                    ? providerElement.GetString()
                    : null;
                BrowserProvider provider;
                switch (name)
                {
                    case "wininet":
                        provider = BrowserProvider.WinInet;
                        break;
                    case "chrome":
                        provider = BrowserProvider.Chrome;
                        break;
                    case "edge":
                        provider = BrowserProvider.Edge;
                        break;
                    case "firefox":
                        provider = BrowserProvider.Firefox;
                        break;
                    default:
                        errors.Add($"{where}: parameters.providers contains unknown provider '{name}'.");
                        continue;
                }

                if (providers.Contains(provider))
                {
                    errors.Add($"{where}: parameters.providers lists '{name}' twice.");
                }

                providers.Add(provider);
            }
        }

        var target = BrowserCacheTarget.Cache;
        var targetName = RequiredString(element, "target", where, errors);
        if (targetName is not null)
        {
            switch (targetName)
            {
                case "cache":
                    target = BrowserCacheTarget.Cache;
                    break;
                case "cookies":
                    target = BrowserCacheTarget.Cookies;
                    break;
                default:
                    errors.Add($"{where}: parameters.target '{targetName}' is not supported.");
                    break;
            }
        }

        return new BrowserCacheParameters(providers, target);
    }

    private static CleanupItemParameters ParsePowercfgParameters(
        JsonElement element, string where, List<string> errors)
    {
        CheckProperties(element, where + ".parameters", PowercfgParametersProperties, errors);
        var action = PowercfgAction.TurnOffHibernation;
        var actionName = RequiredString(element, "action", where, errors);
        if (actionName is not null && actionName != "turnOffHibernation")
        {
            errors.Add($"{where}: parameters.action '{actionName}' is not supported.");
        }

        return new PowercfgParameters(action);
    }

    private static CleanupItemParameters ParseEmptyParameters(
        JsonElement element, string where, List<string> errors)
    {
        CheckProperties(element, where + ".parameters", Array.Empty<string>(), errors);
        return NoParameters.Instance;
    }

    private static CleanupRisk? ParseRisk(JsonElement element, string where, List<string> errors)
    {
        var text = RequiredString(element, "risk", where, errors);
        if (text is null)
        {
            return null;
        }

        switch (text)
        {
            case "safe":
                return CleanupRisk.Safe;
            case "caution":
                return CleanupRisk.Caution;
            case "advanced":
                return CleanupRisk.Advanced;
            default:
                errors.Add($"{where}: risk '{text}' is not one of safe, caution, advanced.");
                return null;
        }
    }

    private static CleanupHandlerKind? ParseHandler(JsonElement element, string where, List<string> errors)
    {
        var text = RequiredString(element, "handler", where, errors);
        if (text is null)
        {
            return null;
        }

        switch (text)
        {
            case "files":
                return CleanupHandlerKind.Files;
            case "dism":
                return CleanupHandlerKind.Dism;
            case "recycleBin":
                return CleanupHandlerKind.RecycleBin;
            case "appx":
                return CleanupHandlerKind.Appx;
            case "browserCache":
                return CleanupHandlerKind.BrowserCache;
            case "customFolder":
                return CleanupHandlerKind.CustomFolder;
            case "powercfg":
                return CleanupHandlerKind.Powercfg;
            default:
                errors.Add($"{where}: handler '{text}' is not known.");
                return null;
        }
    }

    private static string? RequiredString(
        JsonElement element, string name, string where, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            errors.Add($"{where}: '{name}' must be a non-empty string.");
            return null;
        }

        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add($"{where}: '{name}' must be a non-empty string.");
            return null;
        }

        return text;
    }

    private static string? OptionalString(
        JsonElement element, string name, string where, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            errors.Add($"{where}: '{name}' must be a non-empty string.");
            return null;
        }

        return value.GetString();
    }

    private static bool OptionalBool(
        JsonElement element, string name, bool fallback, string where, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
        {
            errors.Add($"{where}: '{name}' must be true or false.");
            return fallback;
        }

        return value.GetBoolean();
    }

    private static List<string> StringArray(
        JsonElement element, string name, string where, List<string> errors)
    {
        var result = new List<string>();
        if (!element.TryGetProperty(name, out var value))
        {
            return result;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{where}: '{name}' must be an array of strings.");
            return result;
        }

        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(entry.GetString()))
            {
                errors.Add($"{where}: '{name}' must contain only non-empty strings.");
                continue;
            }

            result.Add(entry.GetString()!);
        }

        if (result.Count == 0 && value.GetArrayLength() > 0)
        {
            // Errors already recorded per entry.
        }

        return result;
    }

    private static void CheckProperties(
        JsonElement element, string where, IReadOnlyList<string> allowed, List<string> errors)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                errors.Add($"{where}: unknown property '{property.Name}'.");
            }
        }
    }

    private static bool IsLowerKebab(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        var previousDash = false;
        foreach (var ch in value)
        {
            if (ch == '-')
            {
                if (previousDash)
                {
                    return false;
                }

                previousDash = true;
                continue;
            }

            previousDash = false;
            if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')))
            {
                return false;
            }
        }

        return value[0] != '-' && value[value.Length - 1] != '-';
    }
}
