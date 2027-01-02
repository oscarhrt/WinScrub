using System.Runtime.InteropServices;
using WinScrub.Linux.Core.Engine;
using WinScrub.Linux.Core.Manifest;
using WinScrub.Linux.Core.Runtime;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Tests;

public class EngineTests
{
    private static (CleanupEngine Engine, FakeEnvironment Environment) CreateEngine(TempWorkspace workspace)
    {
        var environment = workspace.CreateEnvironment();
        environment.Now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        var context = ExpansionContext.Create(environment);
        return (new CleanupEngine(context, environment), environment);
    }

    [Fact]
    public void Scan_counts_files_and_bytes_and_never_deletes()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var a = workspace.WriteFile("home/testroot/a.tmp", new string('a', 100));
        var b = workspace.WriteFile("home/testroot/sub/b.tmp", new string('b', 50));
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Scan(manifest, [manifest.Items[0]], null);

        Assert.Equal(150, result.TotalReclaimableBytes);
        Assert.Equal(2, result.TotalFileCount);
        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
        Assert.Null(result.Items[0].Note);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Clean_deletes_matching_files_and_reports_each_file()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var a = workspace.WriteFile("home/testroot/a.tmp", new string('a', 100));
        var b = workspace.WriteFile("home/testroot/sub/b.tmp", new string('b', 50));
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.Equal(150, result.TotalBytesCleaned);
        Assert.Equal(2, result.TotalFilesCleaned);
        Assert.Equal(0, result.TotalFilesFailed);
        var item = Assert.Single(result.Items);
        Assert.Equal(ItemStatuses.Ok, item.Status);
        Assert.Equal(2, item.Files.Count);
        Assert.All(item.Files, file =>
        {
            Assert.Equal(FileStatuses.Deleted, file.Status);
            Assert.True(file.Bytes > 0);
            Assert.Equal("deleted", file.Reason);
        });
        Assert.Contains(item.Files, file => file.Path == a);
        Assert.Contains(item.Files, file => file.Path == b);
    }

    [Fact]
    public void Clean_dry_run_reports_would_delete_and_touches_nothing()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var a = workspace.WriteFile("home/testroot/a.tmp", "hello");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(File.Exists(a));
        Assert.Equal(5, result.TotalBytesCleaned);
        Assert.Equal(1, result.TotalFilesCleaned);
        var file = Assert.Single(result.Items[0].Files);
        Assert.Equal(FileStatuses.WouldDelete, file.Status);
        Assert.Equal("dry run", file.Reason);
    }

    [Fact]
    public void Patterns_restrict_which_files_are_cleaned()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "patterns": ["*.log"] }"""));
        var log = workspace.WriteFile("home/testroot/a.log", "1");
        var nestedLog = workspace.WriteFile("home/testroot/sub/b.log", "1");
        var text = workspace.WriteFile("home/testroot/c.txt", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(log));
        Assert.False(File.Exists(nestedLog));
        Assert.True(File.Exists(text));
        Assert.Equal(2, result.TotalFilesCleaned);
    }

    [Fact]
    public void Exclude_children_skips_named_directories_and_files()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "excludeChildren": ["keep", "skip.tmp"] }"""));
        var kept = workspace.WriteFile("home/testroot/keep/a.tmp", "1");
        var skipped = workspace.WriteFile("home/testroot/skip.tmp", "1");
        var cleaned = workspace.WriteFile("home/testroot/other.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.True(File.Exists(kept));
        Assert.True(File.Exists(skipped));
        Assert.False(File.Exists(cleaned));
        Assert.Equal(1, result.TotalFilesCleaned);
    }

    [Fact]
    public void Exclude_patterns_skip_matching_relative_paths()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "excludePatterns": ["**/important.log"] }"""));
        var important = workspace.WriteFile("home/testroot/a/important.log", "1");
        var other = workspace.WriteFile("home/testroot/a/other.log", "1");
        var (engine, _) = CreateEngine(workspace);

        engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.True(File.Exists(important));
        Assert.False(File.Exists(other));
    }

    [Fact]
    public void Min_age_days_keeps_recent_files()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "minAgeDays": 30 }"""));
        var oldFile = workspace.WriteFile("home/testroot/old.log", "1");
        var newFile = workspace.WriteFile("home/testroot/new.log", "1");
        var (engine, environment) = CreateEngine(workspace);
        File.SetLastWriteTimeUtc(oldFile, environment.Now.UtcDateTime.AddDays(-60));
        File.SetLastWriteTimeUtc(newFile, environment.Now.UtcDateTime.AddDays(-1));

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(newFile));
        Assert.Equal(1, result.TotalFilesCleaned);
    }

    [Fact]
    public void Delete_root_removes_files_and_the_empty_root_directory()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "deleteRoot": true }"""));
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var root = workspace.PathOf("home/testroot");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(file));
        Assert.False(Directory.Exists(root));
        Assert.Contains(result.Items[0].Files, entry => entry.Path == root && entry.Status == FileStatuses.Deleted);
    }

    [Fact]
    public void Delete_root_leaves_a_non_empty_directory_in_place()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "deleteRoot": true }"""));
        workspace.WriteFile("home/testroot/sub/a.tmp", "1");
        var root = workspace.PathOf("home/testroot");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.True(Directory.Exists(root));
        var entry = Assert.Single(result.Items[0].Files, file => file.Path == root);
        Assert.Equal(FileStatuses.Skipped, entry.Status);
        Assert.Contains("directory not empty", entry.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Delete_root_dry_run_keeps_directories()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "deleteRoot": true }"""));
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var root = workspace.PathOf("home/testroot");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: true);

        Assert.True(File.Exists(file));
        Assert.True(Directory.Exists(root));
        Assert.Contains(result.Items[0].Files, entry => entry.Path == root && entry.Status == FileStatuses.WouldDelete);
    }

    [Fact]
    public void Symbolic_links_inside_a_root_are_never_followed()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        workspace.WriteFile("home/outside/victim.tmp", "keep me");
        var linkDirectory = Path.Combine(workspace.PathOf("home/testroot"), "linkdir");
        Directory.CreateDirectory(workspace.PathOf("home/testroot"));
        if (!TryCreateDirectoryLink(linkDirectory, workspace.PathOf("home/outside")))
        {
            return;
        }

        var linkFile = Path.Combine(workspace.PathOf("home/testroot"), "linkfile.tmp");
        if (!TryCreateFileLink(linkFile, workspace.PathOf("home/outside/victim.tmp")))
        {
            return;
        }

        var real = workspace.WriteFile("home/testroot/real.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(real));
        Assert.True(File.Exists(workspace.PathOf("home/outside/victim.tmp")));
        Assert.Contains("symbolic link", result.Items[0].Note ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Items[0].Files, file => file.Path.Contains("link", StringComparison.Ordinal));
    }

    [Fact]
    public void Path_filter_narrows_which_files_are_cleaned()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var inside = workspace.WriteFile("home/testroot/sub/a.tmp", "1");
        var outside = workspace.WriteFile("home/testroot/b.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], workspace.PathOf("home/testroot/sub"), dryRun: false);

        Assert.False(File.Exists(inside));
        Assert.True(File.Exists(outside));
        Assert.Equal(1, result.TotalFilesCleaned);
    }

    [Fact]
    public void Path_filter_outside_the_manifest_roots_cleans_nothing()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var other = workspace.WriteFile("home/other", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], other, dryRun: false);

        Assert.True(File.Exists(file));
        Assert.Equal(0, result.TotalFilesCleaned);
    }

    [Fact]
    public void Path_filter_rejects_the_filesystem_root()
    {
        using var workspace = new TempWorkspace();
        var (engine, _) = CreateEngine(workspace);

        Assert.Throws<SafetyException>(() => engine.ValidatePathFilter("/"));
        Assert.Throws<SafetyException>(() => engine.ValidatePathFilter(workspace.PathOf("home/does-not-exist")));
    }

    [Fact]
    public void One_broken_root_does_not_stop_other_items()
    {
        using var workspace = new TempWorkspace();
        workspace.WriteFile("home/real/a.tmp", "1");
        var link = workspace.PathOf("home/brokenroot");
        if (!TryCreateDirectoryLink(link, workspace.PathOf("home/real")))
        {
            return;
        }

        var manifest = TestManifests.Load(
            """
            {
              "schemaVersion": 1,
              "items": [
                { "id": "broken", "titleKey": "Item.broken.Title", "descriptionKey": "Item.broken.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/brokenroot" } ] } },
                { "id": "good", "titleKey": "Item.good.Title", "descriptionKey": "Item.good.Description",
                  "risk": "safe", "defaultSelected": true, "requiresAdmin": false, "handler": "files",
                  "parameters": { "locations": [ { "path": "$HOME/goodroot" } ] } }
              ]
            }
            """);
        var goodFile = workspace.WriteFile("home/goodroot/x.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, manifest.Items, null, dryRun: false);

        Assert.True(File.Exists(workspace.PathOf("home/real/a.tmp")));
        Assert.False(File.Exists(goodFile));
        var broken = result.Items.Single(item => item.ItemId == "broken");
        Assert.Contains("symbolic link", broken.Note, StringComparison.Ordinal);
        var good = result.Items.Single(item => item.ItemId == "good");
        Assert.Equal(1, good.FilesCleaned);
    }

    [Fact]
    public void Root_only_item_is_reported_requires_root_and_not_cleaned_when_not_root()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot" }""", id: "root-item", risk: "caution", defaultSelected: false, requiresAdmin: true));
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var (engine, environment) = CreateEngine(workspace);
        environment.IsRoot = false;

        var scan = engine.Scan(manifest, [manifest.Items[0]], null);
        Assert.Equal(ItemStatuses.RequiresRoot, scan.Items[0].Status);
        Assert.Contains("never calls sudo", scan.Items[0].Note, StringComparison.Ordinal);

        var clean = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);
        Assert.Equal(ItemStatuses.RequiresRoot, clean.Items[0].Status);
        Assert.True(File.Exists(file));
        Assert.Equal(0, clean.TotalFilesFailed);
    }

    [Fact]
    public void Root_only_item_is_cleaned_when_root()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot" }""", id: "root-item", risk: "caution", defaultSelected: false, requiresAdmin: true));
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var (engine, environment) = CreateEngine(workspace);
        environment.IsRoot = true;
        environment.RootHome = workspace.Home;

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(file));
        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
    }

    [Fact]
    public void Trash_handler_removes_trash_files_and_orphaned_metadata_only()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.TrashItem());
        var item = manifest.Items[0];
        var trashed = workspace.WriteFile("home/.local/share/Trash/files/a.txt", "hello");
        var nested = workspace.WriteFile("home/.local/share/Trash/files/dir/b.txt", "world");
        var orphanInfo = workspace.WriteFile("home/.local/share/Trash/info/orphan.txt.trashinfo", "[Trash Info]");
        var liveInfo = workspace.WriteFile("home/.local/share/Trash/info/a.txt.trashinfo", "[Trash Info]");
        var (engine, _) = CreateEngine(workspace);

        var scan = engine.Scan(manifest, [item], null);
        Assert.Equal(10, scan.Items[0].ReclaimableBytes);

        var result = engine.Clean(manifest, [item], null, dryRun: false);

        Assert.False(File.Exists(trashed));
        Assert.False(File.Exists(nested));
        Assert.False(Directory.Exists(workspace.PathOf("home/.local/share/Trash/files/dir")));
        Assert.False(File.Exists(orphanInfo));
        Assert.False(File.Exists(liveInfo));
        Assert.Equal(10, result.TotalBytesCleaned);
    }

    [Fact]
    public void Trash_handler_keeps_metadata_for_files_that_were_not_removed()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(
            """
            {
              "schemaVersion": 1,
              "items": [
                {
                  "id": "trash", "titleKey": "Item.trash.Title", "descriptionKey": "Item.trash.Description",
                  "risk": "caution", "defaultSelected": false, "requiresAdmin": false, "handler": "trash",
                  "parameters": { "directories": ["$XDG_DATA_HOME/Trash"], "minAgeDays": 30 }
                }
              ]
            }
            """);
        var oldFile = workspace.WriteFile("home/.local/share/Trash/files/old.txt", "hello");
        var recentFile = workspace.WriteFile("home/.local/share/Trash/files/recent.txt", "world");
        var oldInfo = workspace.WriteFile("home/.local/share/Trash/info/old.txt.trashinfo", "[Trash Info]");
        var recentInfo = workspace.WriteFile("home/.local/share/Trash/info/recent.txt.trashinfo", "[Trash Info]");
        var (engine, environment) = CreateEngine(workspace);
        File.SetLastWriteTimeUtc(oldFile, environment.Now.UtcDateTime.AddDays(-60));
        File.SetLastWriteTimeUtc(recentFile, environment.Now.UtcDateTime.AddDays(-1));
        File.SetLastWriteTimeUtc(oldInfo, environment.Now.UtcDateTime.AddDays(-60));
        File.SetLastWriteTimeUtc(recentInfo, environment.Now.UtcDateTime.AddDays(-60));

        engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(oldFile));
        Assert.False(File.Exists(oldInfo));
        Assert.True(File.Exists(recentFile));
        Assert.True(File.Exists(recentInfo));
    }

    [Fact]
    public void Trash_scan_is_read_only()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.TrashItem());
        var trashed = workspace.WriteFile("home/.local/share/Trash/files/a.txt", "hello");
        var (engine, _) = CreateEngine(workspace);

        engine.Scan(manifest, [manifest.Items[0]], null);

        Assert.True(File.Exists(trashed));
    }

    [Fact]
    public void Journal_dry_run_does_not_invoke_journalctl()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.JournalItem());
        var (engine, environment) = CreateEngine(workspace);
        var runner = (RecordingCommandRunner)environment.CommandRunner;

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: true);

        Assert.Empty(runner.Calls);
        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
        Assert.Contains("would run journalctl --vacuum-time=30d", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Journal_clean_invokes_journalctl_with_the_manifest_value()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.JournalItem());
        var (engine, environment) = CreateEngine(workspace);
        var runner = (RecordingCommandRunner)environment.CommandRunner;

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        var call = Assert.Single(runner.Calls);
        Assert.Equal("/usr/bin/journalctl", call.FileName);
        Assert.Equal(new[] { "--vacuum-time=30d" }, call.Arguments);
        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
        Assert.Equal("journal vacuum completed", result.Items[0].Note);
    }

    [Fact]
    public void Journal_failure_is_reported_without_throwing()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.JournalItem());
        var (engine, environment) = CreateEngine(workspace);
        var runner = (RecordingCommandRunner)environment.CommandRunner;
        runner.Result = new CommandResult(1, string.Empty, "not running as root", true);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.Equal(ItemStatuses.Error, result.Items[0].Status);
        Assert.Contains("journalctl failed with exit code 1", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_reports_journal_as_not_scannable()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.JournalItem());
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Scan(manifest, [manifest.Items[0]], null);

        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
        Assert.Contains("Journal vacuum is performed during clean", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Hard_links_are_skipped_and_left_in_place()
    {
        if (!OperatingSystem.IsLinux())
        {
            // The Windows development-host probe cannot report link counts; the guard
            // itself is exercised on Linux CI.
            return;
        }

        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var original = workspace.WriteFile("home/testroot/a.tmp", "1");
        var link = Path.Combine(workspace.PathOf("home/testroot"), "hardlink.tmp");
        if (!TryCreateHardLink(link, original))
        {
            return;
        }

        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.True(File.Exists(original));
        Assert.True(File.Exists(link));
        Assert.Equal(0, result.TotalFilesCleaned);
        Assert.Contains("hard link", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Special_files_are_skipped_on_linux()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/testroot" }"""));
        var root = workspace.PathOf("home/testroot");
        Directory.CreateDirectory(root);
        var fifo = Path.Combine(root, "pipe.tmp");
        if (CreateFifo(fifo) != 0)
        {
            return;
        }

        var regular = workspace.WriteFile("home/testroot/a.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.False(File.Exists(regular));
        Assert.Equal(FileKind.Fifo, FileSystemProbe.Probe(fifo).Kind);
        Assert.Contains("special file", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_of_requires_root_item_skips_scanning_when_not_root()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = false;
        var file = workspace.WriteFile("home/testroot/a.tmp", "1");
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot" }""", risk: "caution", defaultSelected: false, requiresAdmin: true));
        var context = ExpansionContext.Create(environment);
        var engine = new CleanupEngine(context, environment);

        var result = engine.Scan(manifest, [manifest.Items[0]], null);

        Assert.Equal(ItemStatuses.RequiresRoot, result.Items[0].Status);
        Assert.Equal(0, result.TotalReclaimableBytes);
        Assert.Equal(0, result.TotalFileCount);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Path_filter_does_not_delete_a_delete_root_above_the_filter()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem(
            """{ "path": "$HOME/testroot", "deleteRoot": true }"""));
        var inside = workspace.WriteFile("home/testroot/sub/a.tmp", "1");
        var outside = workspace.WriteFile("home/testroot/b.tmp", "1");
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Clean(manifest, [manifest.Items[0]], workspace.PathOf("home/testroot/sub"), dryRun: false);

        Assert.False(File.Exists(inside));
        Assert.True(File.Exists(outside));
        Assert.True(Directory.Exists(workspace.PathOf("home/testroot")));
        Assert.Equal(1, result.TotalFilesCleaned);
    }

    [Fact]
    public void Journal_item_reports_error_when_journalctl_is_not_at_a_fixed_path()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.ExecutableFinder = _ => null;
        var manifest = TestManifests.Load(TestManifests.JournalItem());
        var context = ExpansionContext.Create(environment);
        var engine = new CleanupEngine(context, environment);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: false);

        Assert.Equal(ItemStatuses.Error, result.Items[0].Status);
        Assert.Contains("journalctl is not available at a fixed system path", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_manager_dry_run_uses_the_fixed_official_command()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = true;
        environment.RootHome = workspace.Home;
        environment.ExecutableFinder = name => name == "apt-get" ? "/usr/bin/apt-get" : null;
        var manifest = TestManifests.Load(TestManifests.PackageManagerItem("""["apt"]"""));
        var context = ExpansionContext.Create(environment);
        var engine = new CleanupEngine(context, environment);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: true);

        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
        Assert.Contains("dry run: would run /usr/bin/apt-get clean", result.Items[0].Note, StringComparison.Ordinal);
        Assert.Empty(((RecordingCommandRunner)environment.CommandRunner).Calls);
    }

    [Fact]
    public void Package_manager_without_an_executable_reports_an_error()
    {
        using var workspace = new TempWorkspace();
        var environment = workspace.CreateEnvironment();
        environment.IsRoot = true;
        environment.RootHome = workspace.Home;
        environment.ExecutableFinder = _ => null;
        var manifest = TestManifests.Load(TestManifests.PackageManagerItem("""["apt"]"""));
        var context = ExpansionContext.Create(environment);
        var engine = new CleanupEngine(context, environment);

        var result = engine.Clean(manifest, [manifest.Items[0]], null, dryRun: true);

        Assert.Equal(ItemStatuses.Error, result.Items[0].Status);
        Assert.Contains("no supported package manager is available", result.Items[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_with_missing_root_reports_zero_files()
    {
        using var workspace = new TempWorkspace();
        var manifest = TestManifests.Load(TestManifests.FilesItem("""{ "path": "$HOME/never-created" }"""));
        var (engine, _) = CreateEngine(workspace);

        var result = engine.Scan(manifest, [manifest.Items[0]], null);

        Assert.Equal(0, result.TotalFileCount);
        Assert.Equal(ItemStatuses.Ok, result.Items[0].Status);
    }

    private static bool TryCreateDirectoryLink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool TryCreateFileLink(string linkPath, string targetPath)
    {
        try
        {
            File.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool TryCreateHardLink(string linkPath, string targetPath)
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                return Link(targetPath, linkPath) == 0;
            }

            if (OperatingSystem.IsWindows())
            {
                return CreateHardLinkW(linkPath, targetPath, IntPtr.Zero);
            }

            return false;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static int CreateFifo(string path)
    {
        try
        {
            return MkFifo(path, 0x180);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return -1;
        }
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link(string oldpath, string newpath);

    [DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    private static extern int MkFifo(string path, int mode);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}
