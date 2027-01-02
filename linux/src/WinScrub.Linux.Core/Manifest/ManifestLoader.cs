using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Core.Manifest;

/// <summary>
/// Strict manifest loader. Unknown properties, duplicate ids, unknown handlers or risk
/// values, non-safe default selections and invalid handler parameters are rejected with
/// the full error list.
/// </summary>
public static class ManifestLoader
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "WinScrub.Linux.Core.Manifest.cleanup-items.json";

    private static readonly Regex IdPattern = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> RootProperties = new(StringComparer.Ordinal) { "schemaVersion", "items" };

    private static readonly HashSet<string> ItemProperties = new(StringComparer.Ordinal)
    {
        "id", "titleKey", "descriptionKey", "risk", "defaultSelected", "requiresAdmin", "handler",
        "exclusiveGroup", "parameters",
    };

    private static readonly HashSet<string> LocationProperties = new(StringComparer.Ordinal)
    {
        "path", "patterns", "excludePatterns", "excludeChildren", "recursive", "deleteRoot", "minAgeDays",
    };

    private static readonly HashSet<string> FilesParameterProperties = new(StringComparer.Ordinal) { "locations" };
    private static readonly HashSet<string> TrashParameterProperties = new(StringComparer.Ordinal) { "directories", "minAgeDays" };
    private static readonly HashSet<string> JournalParameterProperties = new(StringComparer.Ordinal) { "action", "value" };
    private static readonly HashSet<string> PackageManagerParameterProperties = new(StringComparer.Ordinal) { "managers" };

    private static readonly HashSet<string> SupportedPackageManagers = new(StringComparer.Ordinal) { "apt", "dnf", "pacman" };

    public static CleanupManifest LoadDefault()
    {
        using var stream = typeof(ManifestLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new ManifestValidationException([$"Embedded manifest '{ResourceName}' was not found."]);
        return Load(stream);
    }

    /// <summary>
    /// Loads a manifest from a file. Used by the WINSCRUB_MANIFEST override, which exists for
    /// testing and for advanced users; the safety model still validates every path.
    /// </summary>
    public static CleanupManifest LoadFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Load(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ManifestValidationException([$"Manifest file '{path}' cannot be read: {ex.Message}"]);
        }
    }

    public static CleanupManifest Load(Stream stream)
    {
        var errors = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
            });
            return Parse(document.RootElement, errors);
        }
        catch (JsonException ex)
        {
            throw new ManifestValidationException([$"Invalid JSON: {ex.Message}"]);
        }
    }

    private static CleanupManifest Parse(JsonElement root, List<string> errors)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new ManifestValidationException(["Manifest root must be a JSON object."]);
        }

        CheckUnknownProperties(root, RootProperties, "root", errors);

        var schemaVersion = 0;
        if (!root.TryGetProperty("schemaVersion", out var schemaElement) || schemaElement.ValueKind != JsonValueKind.Number ||
            !schemaElement.TryGetInt32(out schemaVersion))
        {
            errors.Add("schemaVersion must be an integer.");
        }
        else if (schemaVersion != SupportedSchemaVersion)
        {
            errors.Add($"Unsupported schemaVersion {schemaVersion}; expected {SupportedSchemaVersion}.");
        }

        var items = new List<CleanupItem>();
        if (!root.TryGetProperty("items", out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add("items must be an array.");
            throw new ManifestValidationException(errors);
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var itemElement in itemsElement.EnumerateArray())
        {
            var path = $"items[{index}]";
            var item = ParseItem(itemElement, path, errors);
            if (item is not null)
            {
                if (!ids.Add(item.Id))
                {
                    errors.Add($"{path}: duplicate id '{item.Id}'.");
                }
                else
                {
                    items.Add(item);
                }
            }

            index++;
        }

        if (errors.Count > 0)
        {
            throw new ManifestValidationException(errors);
        }

        return new CleanupManifest(schemaVersion, items);
    }

    private static CleanupItem? ParseItem(JsonElement element, string path, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path}: item must be an object.");
            return null;
        }

        var errorCount = errors.Count;
        CheckUnknownProperties(element, ItemProperties, path, errors);

        var id = RequiredString(element, "id", path, errors);
        if (id is not null && !IdPattern.IsMatch(id))
        {
            errors.Add($"{path}: id '{id}' must be lower-kebab-case.");
        }

        var titleKey = RequiredString(element, "titleKey", path, errors);
        var descriptionKey = RequiredString(element, "descriptionKey", path, errors);

        var riskText = RequiredString(element, "risk", path, errors);
        var risk = RiskLevel.Safe;
        if (riskText is not null)
        {
            try
            {
                risk = RiskLevels.Parse(riskText);
            }
            catch (ArgumentException)
            {
                errors.Add($"{path}: unknown risk '{riskText}'.");
            }
        }

        var defaultSelected = RequiredBool(element, "defaultSelected", path, errors);
        var requiresAdmin = RequiredBool(element, "requiresAdmin", path, errors);

        if (defaultSelected == true && risk != RiskLevel.Safe)
        {
            errors.Add($"{path}: defaultSelected may only be true for safe items.");
        }

        var handler = RequiredString(element, "handler", path, errors);
        if (handler is not null && !HandlerKinds.All.Contains(handler, StringComparer.Ordinal))
        {
            errors.Add($"{path}: unknown handler '{handler}'.");
        }

        string? exclusiveGroup = null;
        if (element.TryGetProperty("exclusiveGroup", out var groupElement))
        {
            if (groupElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(groupElement.GetString()))
            {
                errors.Add($"{path}: exclusiveGroup must be a non-empty string.");
            }
            else
            {
                exclusiveGroup = groupElement.GetString();
            }
        }

        var parameters = new CleanupParameters();
        if (!element.TryGetProperty("parameters", out var parametersElement) || parametersElement.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path}: parameters must be an object.");
        }
        else if (handler is not null && HandlerKinds.All.Contains(handler, StringComparer.Ordinal))
        {
            parameters = ParseParameters(handler, parametersElement, $"{path}.parameters", errors);
        }

        if (errors.Count != errorCount || id is null || titleKey is null || descriptionKey is null ||
            riskText is null || handler is null || defaultSelected is null || requiresAdmin is null)
        {
            return null;
        }

        return new CleanupItem(id, titleKey, descriptionKey, risk, defaultSelected.Value, requiresAdmin.Value,
            handler, exclusiveGroup, parameters);
    }

    private static CleanupParameters ParseParameters(string handler, JsonElement element, string path, List<string> errors)
    {
        switch (handler)
        {
            case HandlerKinds.Files:
                CheckUnknownProperties(element, FilesParameterProperties, path, errors);
                return new CleanupParameters
                {
                    Locations = ParseLocations(element, path, errors),
                };

            case HandlerKinds.Trash:
                {
                    CheckUnknownProperties(element, TrashParameterProperties, path, errors);
                    var directories = ParseStringArray(element, "directories", path, errors, required: true);
                    foreach (var directory in directories)
                    {
                        ValidateTemplate(directory, $"{path}.directories", errors);
                    }

                    var minAgeDays = OptionalNonNegativeInt(element, "minAgeDays", path, errors);
                    return new CleanupParameters { Directories = directories, MinAgeDays = minAgeDays };
                }

            case HandlerKinds.Journal:
                {
                    CheckUnknownProperties(element, JournalParameterProperties, path, errors);
                    var action = RequiredString(element, "action", path, errors);
                    var value = RequiredString(element, "value", path, errors);
                    if (action is not null && action != "vacuumTime")
                    {
                        errors.Add($"{path}: unsupported journal action '{action}'.");
                    }

                    if (value is not null && !Regex.IsMatch(value, "^[0-9]+(?:d|w|M|y|s)$", RegexOptions.CultureInvariant))
                    {
                        errors.Add($"{path}: journal value '{value}' must be a number followed by s, d, w, M or y.");
                    }

                    return new CleanupParameters { Action = action, Value = value };
                }

            case HandlerKinds.PackageManager:
                {
                    CheckUnknownProperties(element, PackageManagerParameterProperties, path, errors);
                    var managers = ParseStringArray(element, "managers", path, errors, required: true);
                    foreach (var manager in managers)
                    {
                        if (!SupportedPackageManagers.Contains(manager))
                        {
                            errors.Add($"{path}: unsupported package manager '{manager}'.");
                        }
                    }

                    return new CleanupParameters { Managers = managers.Distinct(StringComparer.Ordinal).ToList() };
                }

            default:
                return new CleanupParameters();
        }
    }

    private static IReadOnlyList<CleanupLocation> ParseLocations(JsonElement element, string path, List<string> errors)
    {
        if (!element.TryGetProperty("locations", out var locationsElement) || locationsElement.ValueKind != JsonValueKind.Array ||
            locationsElement.GetArrayLength() == 0)
        {
            errors.Add($"{path}: locations must be a non-empty array.");
            return [];
        }

        var locations = new List<CleanupLocation>();
        var index = 0;
        foreach (var locationElement in locationsElement.EnumerateArray())
        {
            var locationPath = $"{path}.locations[{index}]";
            index++;
            if (locationElement.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{locationPath}: location must be an object.");
                continue;
            }

            CheckUnknownProperties(locationElement, LocationProperties, locationPath, errors);
            var template = RequiredString(locationElement, "path", locationPath, errors);
            if (template is not null)
            {
                ValidateTemplate(template, locationPath, errors);
            }

            var patterns = ParseStringArray(locationElement, "patterns", locationPath, errors, required: false);
            var excludePatterns = ParseStringArray(locationElement, "excludePatterns", locationPath, errors, required: false);
            var excludeChildren = ParseStringArray(locationElement, "excludeChildren", locationPath, errors, required: false);
            var recursive = OptionalBool(locationElement, "recursive", true, locationPath, errors);
            var deleteRoot = OptionalBool(locationElement, "deleteRoot", false, locationPath, errors);
            var minAgeDays = OptionalNonNegativeInt(locationElement, "minAgeDays", locationPath, errors);

            if (deleteRoot && (patterns.Count > 0 || excludePatterns.Count > 0))
            {
                errors.Add($"{locationPath}: deleteRoot cannot be combined with patterns or excludePatterns.");
            }

            if (template is null)
            {
                continue;
            }

            locations.Add(new CleanupLocation(template, patterns, excludePatterns, excludeChildren, recursive,
                deleteRoot, minAgeDays));
        }

        return locations;
    }

    private static void ValidateTemplate(string template, string path, List<string> errors)
    {
        try
        {
            PathTemplate.Validate(template);
        }
        catch (SafetyException ex)
        {
            errors.Add($"{path}: {ex.Message}");
            return;
        }

        if (string.Equals(template, "$HOME", StringComparison.Ordinal))
        {
            errors.Add($"{path}: $HOME itself is never a cleanup root.");
        }
    }

    private static void CheckUnknownProperties(JsonElement element, HashSet<string> allowed, string path, List<string> errors)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                errors.Add($"{path}: unknown property '{property.Name}'.");
            }
        }
    }

    private static string? RequiredString(JsonElement element, string name, string path, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            errors.Add($"{path}: {name} must be a non-empty string.");
            return null;
        }

        return value.GetString();
    }

    private static bool? RequiredBool(JsonElement element, string name, string path, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add($"{path}: {name} must be a boolean.");
            return null;
        }

        return value.GetBoolean();
    }

    private static bool OptionalBool(JsonElement element, string name, bool defaultValue, string path, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return defaultValue;
        }

        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add($"{path}: {name} must be a boolean.");
            return defaultValue;
        }

        return value.GetBoolean();
    }

    private static int OptionalNonNegativeInt(JsonElement element, string name, string path, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return 0;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number < 0)
        {
            errors.Add($"{path}: {name} must be a non-negative integer.");
            return 0;
        }

        return number;
    }

    private static IReadOnlyList<string> ParseStringArray(
        JsonElement element,
        string name,
        string path,
        List<string> errors,
        bool required)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            if (required)
            {
                errors.Add($"{path}: {name} is required.");
            }

            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{path}: {name} must be an array of strings.");
            return [];
        }

        var result = new List<string>();
        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(entry.GetString()))
            {
                errors.Add($"{path}: {name} must contain non-empty strings.");
                continue;
            }

            var text = entry.GetString()!;
            if (text.Contains('/') && name == "excludeChildren")
            {
                errors.Add($"{path}: {name} entries must be single path segment patterns.");
                continue;
            }

            result.Add(text);
        }

        return result;
    }
}
