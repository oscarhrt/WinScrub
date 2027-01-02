using WinScrub.Linux.Core;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Resources;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Tests;

public class ManifestTests
{
    private const string ValidItemPrefix =
        """
        "id": "test-item",
        "titleKey": "Item.test-item.Title",
        "descriptionKey": "Item.test-item.Description",
        "risk": "safe",
        "defaultSelected": true,
        "requiresAdmin": false,
        "handler": "files",
        "parameters": { "locations": [ { "path": "$HOME/testroot" } ] }
        """;

    private static string ManifestWithItem(string itemBody) =>
        $$"""{ "schemaVersion": 1, "items": [ { {{itemBody}} } ] }""";

    [Fact]
    public void Default_manifest_has_schema_version_one_and_unique_items()
    {
        var manifest = ManifestLoader.LoadDefault();
        Assert.Equal(1, manifest.SchemaVersion);
        Assert.Equal(9, manifest.Items.Count);
        Assert.Equal(manifest.Items.Count, manifest.Items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Only_safe_items_may_be_default_selected()
    {
        var manifest = ManifestLoader.LoadDefault();
        Assert.All(manifest.Items, item => Assert.False(item.DefaultSelected && item.Risk != RiskLevel.Safe));
        Assert.Contains(manifest.Items, item => item.DefaultSelected);
    }

    [Fact]
    public void Every_item_has_a_title_and_description_resource()
    {
        var manifest = ManifestLoader.LoadDefault();
        foreach (var item in manifest.Items)
        {
            Assert.NotEqual($"Item.{item.Id}.Title", Strings.ItemTitle(item.Id));
            Assert.NotEqual($"Item.{item.Id}.Description", Strings.ItemDescription(item.Id));
        }
    }

    [Fact]
    public void Default_manifest_uses_conservative_risks_and_log_patterns()
    {
        var manifest = ManifestLoader.LoadDefault();
        var journal = manifest.Items.Single(item => item.Id == "journal-vacuum");
        var developers = manifest.Items.Single(item => item.Id == "developer-caches");
        var packageCache = manifest.Items.Single(item => item.Id == "package-cache");
        var userLogs = manifest.Items.Single(item => item.Id == "user-logs");

        Assert.Equal(RiskLevel.Advanced, journal.Risk);
        Assert.Equal(RiskLevel.Advanced, developers.Risk);
        Assert.Equal("packageManager", packageCache.Handler);
        Assert.DoesNotContain(developers.Parameters.Locations, location => location.Path.Contains(".m2/repository", StringComparison.Ordinal));
        Assert.DoesNotContain(userLogs.Parameters.Locations.SelectMany(location => location.Patterns),
            pattern => pattern is "**/*.old" or "**/*.gz");
    }

    [Fact]
    public void Every_path_template_is_valid_and_never_the_filesystem_root_or_home()
    {
        var manifest = ManifestLoader.LoadDefault();
        var templates = manifest.Items
            .SelectMany(item => item.Parameters.Locations.Select(location => location.Path)
                .Concat(item.Parameters.Directories))
            .ToList();

        Assert.NotEmpty(templates);
        Assert.DoesNotContain("/", templates);
        Assert.DoesNotContain("$HOME", templates);
        foreach (var template in templates)
        {
            PathTemplate.Validate(template);
        }
    }

    [Fact]
    public void Root_only_items_are_marked_requires_admin()
    {
        var manifest = ManifestLoader.LoadDefault();
        var rootOnly = manifest.Items.Where(item => item.Id is "system-logs" or "package-cache" or "journal-vacuum").ToList();
        Assert.Equal(3, rootOnly.Count);
        Assert.All(rootOnly, item => Assert.True(item.RequiresAdmin));
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 2, "items": [] }""")]
    [InlineData("""{ "schemaVersion": 1, "items": [], "unknown": true }""")]
    [InlineData("""{ "schemaVersion": 1, "items": [ { "id": "x" } ] }""")]
    [InlineData("""{ "schemaVersion": 1 }""")]
    [InlineData("""{ "schemaVersion": "1", "items": [] }""")]
    public void Malformed_manifests_are_rejected(string json)
    {
        Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
    }

    [Fact]
    public void Invalid_json_is_rejected()
    {
        Assert.Throws<ManifestValidationException>(() => TestManifests.Load("{ not json"));
    }

    [Fact]
    public void Non_safe_default_selected_is_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace("\"risk\": \"safe\"", "\"risk\": \"caution\""));
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("defaultSelected may only be true for safe items", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_handler_is_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace("\"handler\": \"files\"", "\"handler\": \"dism\""));
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("unknown handler", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_risk_is_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace("\"risk\": \"safe\"", "\"risk\": \"extreme\""));
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("unknown risk", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_item_property_is_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix + ", \"extra\": true");
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("unknown property 'extra'", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_ids_are_rejected()
    {
        var item = "{" + ValidItemPrefix + "}";
        var json = $$"""{ "schemaVersion": 1, "items": [ {{item}}, {{item}} ] }""";
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("duplicate id", StringComparison.Ordinal));
    }

    [Fact]
    public void Home_itself_as_a_cleanup_root_is_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace("$HOME/testroot", "$HOME"));
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("$HOME itself is never a cleanup root", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("$EVIL/x")]
    [InlineData("relative/x")]
    [InlineData("$HOME/../x")]
    [InlineData("$HOME/")]
    [InlineData("$HOME/x/$XDG_CACHE_HOME")]
    public void Invalid_path_templates_are_rejected(string template)
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace("$HOME/testroot", template));
        Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
    }

    [Fact]
    public void Journal_action_and_value_are_validated()
    {
        var badAction = """
        { "schemaVersion": 1, "items": [ {
          "id": "j", "titleKey": "Item.j.Title", "descriptionKey": "Item.j.Description",
          "risk": "caution", "defaultSelected": false, "requiresAdmin": false,
          "handler": "journal", "parameters": { "action": "delete", "value": "30d" } } ] }
        """;
        var badValue = badAction.Replace("\"action\": \"delete\"", "\"action\": \"vacuumTime\"")
            .Replace("\"value\": \"30d\"", "\"value\": \"30x\"");
        Assert.Contains(Assert.Throws<ManifestValidationException>(() => TestManifests.Load(badAction)).Errors,
            error => error.Contains("unsupported journal action", StringComparison.Ordinal));
        Assert.Contains(Assert.Throws<ManifestValidationException>(() => TestManifests.Load(badValue)).Errors,
            error => error.Contains("journal value", StringComparison.Ordinal));
    }

    [Fact]
    public void Delete_root_cannot_be_combined_with_patterns()
    {
        var json = TestManifests.FilesItem("""{ "path": "$HOME/testroot", "deleteRoot": true, "patterns": ["*.tmp"] }""");
        var exception = Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
        Assert.Contains(exception.Errors, error => error.Contains("deleteRoot cannot be combined", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_locations_are_rejected()
    {
        var json = ManifestWithItem(ValidItemPrefix.Replace(
            "\"parameters\": { \"locations\": [ { \"path\": \"$HOME/testroot\" } ] }", "\"parameters\": {}"));
        Assert.Throws<ManifestValidationException>(() => TestManifests.Load(json));
    }
}
