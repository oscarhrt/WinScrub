using System.Text;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Runtime;

namespace WinScrub.Linux.Tests;

/// <summary>Deterministic, hermetic runtime environment for tests.</summary>
internal sealed class FakeEnvironment : IRuntimeEnvironment
{
    private readonly Dictionary<string, string?> _variables = new(StringComparer.Ordinal);

    public string? GetEnvironmentVariable(string name) =>
        _variables.TryGetValue(name, out var value) ? value : null;

    public void Set(string name, string? value) => _variables[name] = value;

    public bool IsRoot { get; set; }

    public string? RootHome { get; set; }

    public DateTimeOffset Now { get; set; } = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    public string OsDescription => "test";

    public string Architecture => "test";

    public ICommandRunner CommandRunner { get; set; } = new RecordingCommandRunner();

    public Func<string, string?> ExecutableFinder { get; set; } = name => "/usr/bin/" + name;

    public string? FindExecutable(string name) => ExecutableFinder(name);
}

/// <summary>Records external command invocations and returns a configurable result.</summary>
internal sealed class RecordingCommandRunner : ICommandRunner
{
    public List<(string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

    public CommandResult Result { get; set; } = new(0, string.Empty, string.Empty, true);

    public CommandResult Run(string fileName, IReadOnlyList<string> arguments)
    {
        Calls.Add((fileName, arguments.ToList()));
        return Result;
    }
}

/// <summary>
/// A throwaway HOME tree with the XDG directories already created. Every test that touches
/// the filesystem uses this so no real user data, /etc or /var is ever modified.
/// </summary>
internal sealed class TempWorkspace : IDisposable
{
    public TempWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "winscrub-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Home);
        Directory.CreateDirectory(CacheHome);
        Directory.CreateDirectory(ConfigHome);
        Directory.CreateDirectory(DataHome);
        Directory.CreateDirectory(StateHome);
    }

    public string Root { get; }

    public string Home => Path.Combine(Root, "home");

    public string CacheHome => Path.Combine(Home, ".cache");

    public string ConfigHome => Path.Combine(Home, ".config");

    public string DataHome => Path.Combine(Home, ".local", "share");

    public string StateHome => Path.Combine(Home, ".local", "state");

    public string ConfigDirectory => Path.Combine(ConfigHome, "winscrub");

    public string DataDirectory => Path.Combine(DataHome, "winscrub");

    public string StateDirectory => Path.Combine(StateHome, "winscrub");

    public string HistoryFile => Path.Combine(DataDirectory, "history.jsonl");

    public FakeEnvironment CreateEnvironment()
    {
        var environment = new FakeEnvironment();
        environment.Set("HOME", Home);
        environment.Set("XDG_CACHE_HOME", CacheHome);
        environment.Set("XDG_CONFIG_HOME", ConfigHome);
        environment.Set("XDG_DATA_HOME", DataHome);
        environment.Set("XDG_STATE_HOME", StateHome);
        return environment;
    }

    public string PathOf(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public string WriteFile(string relativePath, string content = "x")
    {
        var path = PathOf(relativePath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort cleanup of the temp tree.
        }
    }
}

/// <summary>Builders for small, self-contained manifests used by the tests.</summary>
internal static class TestManifests
{
    public static CleanupManifest Load(string json) =>
        ManifestLoader.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    public static string FilesItem(
        string locationsJson,
        string id = "test-cache",
        string risk = "safe",
        bool defaultSelected = true,
        bool requiresAdmin = false) =>
        $$"""
        {
          "schemaVersion": 1,
          "items": [
            {
              "id": "{{id}}",
              "titleKey": "Item.{{id}}.Title",
              "descriptionKey": "Item.{{id}}.Description",
              "risk": "{{risk}}",
              "defaultSelected": {{(defaultSelected ? "true" : "false")}},
              "requiresAdmin": {{(requiresAdmin ? "true" : "false")}},
              "handler": "files",
              "parameters": { "locations": [ {{locationsJson}} ] }
            }
          ]
        }
        """;

    public static string TrashItem() =>
        """
        {
          "schemaVersion": 1,
          "items": [
            {
              "id": "trash",
              "titleKey": "Item.trash.Title",
              "descriptionKey": "Item.trash.Description",
              "risk": "caution",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "trash",
              "parameters": { "directories": ["$XDG_DATA_HOME/Trash"], "minAgeDays": 0 }
            }
          ]
        }
        """;

    public static string JournalItem(bool requiresAdmin = false) =>
        $$"""
        {
          "schemaVersion": 1,
          "items": [
            {
              "id": "journal-vacuum",
              "titleKey": "Item.journal-vacuum.Title",
              "descriptionKey": "Item.journal-vacuum.Description",
              "risk": "caution",
              "defaultSelected": false,
              "requiresAdmin": {{(requiresAdmin ? "true" : "false")}},
              "handler": "journal",
              "parameters": { "action": "vacuumTime", "value": "30d" }
            }
          ]
        }
        """;

    public static string PackageManagerItem(string managersJson) =>
        $$"""
        {
          "schemaVersion": 1,
          "items": [
            {
              "id": "package-cache",
              "titleKey": "Item.package-cache.Title",
              "descriptionKey": "Item.package-cache.Description",
              "risk": "caution",
              "defaultSelected": false,
              "requiresAdmin": true,
              "handler": "packageManager",
              "parameters": { "managers": {{managersJson}} }
            }
          ]
        }
        """;
}
