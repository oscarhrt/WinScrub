namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WinScrub.Core.Cleaning;
using WinScrub.Core.Manifest;
using WinScrub.Core.Platform;
using WinScrub.Core.Safety;

[TestClass]
public sealed class CleanModelsTests
{
    [TestMethod]
    public void CleanRequest_NormalizesDrivesAndDeduplicates()
    {
        var request = new CleanRequest(new[] { "c", "C:", "d\\", "D:/" }, new[] { "item1" });

        Assert.AreEqual(2, request.Drives.Count);
        Assert.AreEqual("C", request.Drives[0]);
        Assert.AreEqual("D", request.Drives[1]);
        Assert.AreEqual(0, request.CustomFolders.Count);
    }

    [TestMethod]
    public void CleanRequest_KeepsCustomFolders()
    {
        var request = new CleanRequest(new[] { "C" }, new[] { "item1" }, new[] { @"C:\Temp\Custom" });

        Assert.AreEqual(1, request.CustomFolders.Count);
        Assert.AreEqual(@"C:\Temp\Custom", request.CustomFolders[0]);
    }

    [TestMethod]
    public void CleanRequest_EmptyDrives_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CleanRequest(Array.Empty<string>(), new[] { "item1" }));
    }

    [TestMethod]
    public void CleanRequest_EmptyItemIds_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CleanRequest(new[] { "C" }, Array.Empty<string>()));
    }

    [TestMethod]
    public void CleanRequest_InvalidDrive_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CleanRequest(new[] { "1" }, new[] { "item1" }));
    }

    [TestMethod]
    public void CleanRequest_NullDrives_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new CleanRequest(null!, new[] { "item1" }));
    }

    [TestMethod]
    public void CleanRequest_NullItemIds_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new CleanRequest(new[] { "C" }, null!));
    }

    [TestMethod]
    public void CleanResult_Totals_AreSummed()
    {
        var items = new List<CleanItemResult>
        {
            new("item1", 1000, 5, 1, 2, CleanItemStatus.Completed, Array.Empty<string>()),
            new("item2", 2000, 3, 4, 0, CleanItemStatus.Completed, Array.Empty<string>()),
        };
        var result = new CleanResult(items);

        Assert.AreEqual(3000, result.TotalBytesCleaned);
        Assert.AreEqual(8, result.TotalFilesCleaned);
        Assert.AreEqual(5, result.TotalFilesSkipped);
        Assert.AreEqual(2, result.TotalFilesFailed);
    }

    [TestMethod]
    public void CleanItemResult_SevenArgumentConstructor_HasNoFiles()
    {
        var item = new CleanItemResult("item1", 10, 1, 0, 0, CleanItemStatus.Completed, new[] { "note" });

        Assert.AreEqual("item1", item.ItemId);
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(1, item.Notes.Count);
        Assert.AreEqual(0, item.Files.Count);
    }
}

[TestClass]
public sealed class CleanupCleanerTests
{
    private sealed class FakePlatform : IPlatform
    {
        public Dictionary<string, string> EnvironmentVariables { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool IsAdmin { get; set; } = true;
        public bool IsWindowsOS { get; set; } = true;
        public string? SteamRoot { get; set; }
        public Dictionary<string, DriveSpace> Drives { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, RecycleBinEmptyResult> RecycleBinEmptyResults { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> EmptyRecycleBinCalls { get; } = new();
        public List<ProcessResult> ProcessResults { get; } = new();
        public List<ProcessCall> ProcessCalls { get; } = new();
        private int _processIndex = 0;

        public string? GetEnvironmentVariable(string name) =>
            EnvironmentVariables.TryGetValue(name, out var value) ? value : null;

        public bool IsAdministrator => IsAdmin;
        public bool IsWindows => IsWindowsOS;

        public string? ResolveLocator(string locator) =>
            string.Equals(locator, "steam", StringComparison.OrdinalIgnoreCase) ? SteamRoot : null;

        public DriveSpace? GetDrive(string driveLetter)
        {
            var norm = PathSafety.NormalizeDrive(driveLetter);
            return Drives.TryGetValue(norm, out var ds) ? ds : null;
        }

        public RecycleBinState QueryRecycleBin(string driveRoot) => RecycleBinState.Failure("Not used by cleaner");

        public RecycleBinEmptyResult EmptyRecycleBin(string driveRoot)
        {
            EmptyRecycleBinCalls.Add(driveRoot);
            var driveLetter = PathSafety.GetDriveLetter(driveRoot);
            return driveLetter is not null && RecycleBinEmptyResults.TryGetValue(driveLetter, out var result)
                ? result
                : RecycleBinEmptyResult.Success();
        }

        public ProcessResult RunProcess(string fileName, string arguments, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ProcessCalls.Add(new ProcessCall(fileName, arguments, timeout));
            if (_processIndex < ProcessResults.Count)
            {
                return ProcessResults[_processIndex++];
            }
            return new ProcessResult(false, -1, "", "No fake result configured");
        }
    }

    private sealed class ProcessCall
    {
        public ProcessCall(string fileName, string arguments, TimeSpan timeout)
        {
            FileName = fileName;
            Arguments = arguments;
            Timeout = timeout;
        }

        public string FileName { get; }
        public string Arguments { get; }
        public TimeSpan Timeout { get; }
    }

    private sealed class ListProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = new();

        public void Report(T value) => Reports.Add(value);
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WinScrubCleanerTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Combine(params string[] parts)
        {
            var result = Path;
            foreach (var part in parts)
            {
                result = System.IO.Path.Combine(result, part);
            }
            return result;
        }

        public void Dispose()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (Directory.Exists(Path))
                    {
                        Directory.Delete(Path, true);
                    }
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(50);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(50);
                }
            }
        }
    }

    private static string GetTempDrive()
    {
        var tempPath = Path.GetTempPath();
        var drive = PathSafety.GetDriveLetter(tempPath);
        return drive ?? "C";
    }

    private static CleanupManifest LoadManifest(string itemsJson)
    {
        var json = "{\n  \"schemaVersion\": 1,\n  \"items\": [\n" + itemsJson + "\n  ]\n}";
        return ManifestLoader.Load(json);
    }

    private static string FilesItem(string id, bool requiresAdmin, string pathTemplate, string extraLocationFields = "", string extraItemFields = "")
    {
        var escapedPath = pathTemplate.Replace("\\", "\\\\");
        return $$"""
            {
              "id": "{{id}}",
              "titleKey": "Item.{{id}}.Title",
              "descriptionKey": "Item.{{id}}.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": {{(requiresAdmin ? "true" : "false")}},
              "handler": "files",
              {{extraItemFields}}
              "parameters": {
                "locations": [
                  { "path": "{{escapedPath}}"{{extraLocationFields}} }
                ]
              }
            }
            """;
    }

    private static CleanupCleaner CreateCleaner(string itemsJson, FakePlatform platform)
    {
        return new CleanupCleaner(LoadManifest(itemsJson), platform);
    }

    [TestMethod]
    public void Cleaner_UnknownItemId_ThrowsArgumentException()
    {
        var platform = new FakePlatform();
        var cleaner = CreateCleaner(FilesItem("test-temp", false, @"%TEMP%\CleanTest"), platform);
        var request = new CleanRequest(new[] { GetTempDrive() }, new[] { "does-not-exist" });

        Assert.Throws<ArgumentException>(() => cleaner.CleanAsync(request));
    }

    [TestMethod]
    public void Cleaner_NullRequest_ThrowsArgumentNullException()
    {
        var platform = new FakePlatform();
        var cleaner = CreateCleaner(FilesItem("test-temp", false, @"%TEMP%\CleanTest"), platform);

        Assert.Throws<ArgumentNullException>(() => cleaner.CleanAsync(null!));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_DeletesMatchingFilesAndKeepsExcluded()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("CleanTest");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 100));
        File.WriteAllText(Path.Combine(cleanDir, "b.log"), new string('y', 200));
        File.WriteAllText(Path.Combine(cleanDir, "keep.tmp"), new string('z', 300));
        var subDir = Path.Combine(cleanDir, "sub");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "c.tmp"), new string('w', 400));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-temp", false, @"%TEMP%\CleanTest", ", \"patterns\": [\"*.tmp\"], \"excludePatterns\": [\"keep.tmp\"], \"recursive\": true");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-temp" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(1, result.Items.Count);
        var item = result.Items[0];
        Assert.AreEqual("test-temp", item.ItemId);
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(2, item.FilesCleaned); // a.tmp (100) + sub\c.tmp (400)
        Assert.AreEqual(500, item.BytesCleaned);
        Assert.IsFalse(File.Exists(Path.Combine(cleanDir, "a.tmp")));
        Assert.IsFalse(File.Exists(Path.Combine(subDir, "c.tmp")));
        Assert.IsTrue(File.Exists(Path.Combine(cleanDir, "b.log")));
        Assert.IsTrue(File.Exists(Path.Combine(cleanDir, "keep.tmp")));
        Assert.AreEqual(500, result.TotalBytesCleaned);
        Assert.AreEqual(2, result.TotalFilesCleaned);
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_NonRecursive_KeepsSubdirectoryFiles()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("CleanNonRec");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 100));
        var subDir = Path.Combine(cleanDir, "sub");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "b.tmp"), new string('y', 200));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-nonrec", false, @"%TEMP%\CleanNonRec", ", \"patterns\": [\"*.tmp\"], \"recursive\": false");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-nonrec" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(1, item.FilesCleaned);
        Assert.AreEqual(100, item.BytesCleaned);
        Assert.IsFalse(File.Exists(Path.Combine(cleanDir, "a.tmp")));
        Assert.IsTrue(File.Exists(Path.Combine(subDir, "b.tmp")));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_DeleteRoot_RemovesRootDirectory()
    {
        using var temp = new TempDir();
        var rootDir = temp.Combine("Old");
        var nested = Path.Combine(rootDir, "nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(rootDir, "a.bin"), new string('x', 150));
        File.WriteAllText(Path.Combine(nested, "b.bin"), new string('y', 250));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-old", false, @"%TEMP%\Old", ", \"deleteRoot\": true");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-old" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(2, item.FilesCleaned);
        Assert.AreEqual(400, item.BytesCleaned);
        Assert.IsFalse(Directory.Exists(rootDir));
        Assert.IsFalse(Directory.Exists(nested));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_LockedFile_SkippedAndReported()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("Locked");
        Directory.CreateDirectory(cleanDir);
        var lockedPath = Path.Combine(cleanDir, "locked.tmp");
        var freePath = Path.Combine(cleanDir, "free.tmp");
        File.WriteAllText(lockedPath, new string('x', 100));
        File.WriteAllText(freePath, new string('y', 50));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-locked", false, @"%TEMP%\Locked", ", \"patterns\": [\"*.tmp\"], \"recursive\": false");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-locked" });

        using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = await cleaner.CleanAsync(request);

            var item = result.Items[0];
            Assert.AreEqual(CleanItemStatus.Completed, item.Status);
            Assert.AreEqual(1, item.FilesCleaned);
            Assert.AreEqual(50, item.BytesCleaned);
            Assert.IsTrue(item.FilesSkipped >= 1);
            Assert.IsTrue(File.Exists(lockedPath));
            Assert.IsFalse(File.Exists(freePath));
            Assert.IsTrue(item.Notes.Any(n => n.Contains("in use", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(item.Files.Any(f => f.Status == CleanFileStatus.Skipped && f.Path.EndsWith("locked.tmp", StringComparison.OrdinalIgnoreCase)));
        }
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_HardLink_Skipped()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("HardLinks");
        Directory.CreateDirectory(cleanDir);
        var first = Path.Combine(cleanDir, "first.tmp");
        var second = Path.Combine(cleanDir, "second.tmp");
        File.WriteAllText(first, new string('x', 100));

        if (!CreateHardLinkW(second, first, IntPtr.Zero))
        {
            return; // Hard links not supported on this file system.
        }

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-hardlink", false, @"%TEMP%\HardLinks", ", \"patterns\": [\"*.tmp\"], \"recursive\": false");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-hardlink" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.IsTrue(item.FilesSkipped >= 1);
        Assert.IsTrue(File.Exists(first));
        Assert.IsTrue(File.Exists(second));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_Junction_SkippedAndTargetUntouched()
    {
        using var temp = new TempDir();
        var targetDir = temp.Combine("Target");
        Directory.CreateDirectory(targetDir);
        var targetFile = Path.Combine(targetDir, "target.tmp");
        File.WriteAllText(targetFile, new string('t', 100));

        var cleanDir = temp.Combine("JunctionRoot");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "normal.tmp"), new string('n', 20));
        var junction = Path.Combine(cleanDir, "link");
        if (!CreateJunction(junction, targetDir))
        {
            return; // Junctions not available in this environment.
        }

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-junction", false, @"%TEMP%\JunctionRoot", ", \"patterns\": [\"*.tmp\"], \"recursive\": true");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-junction" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(1, item.FilesCleaned);
        Assert.AreEqual(20, item.BytesCleaned);
        Assert.IsTrue(item.FilesSkipped >= 1);
        Assert.IsTrue(File.Exists(targetFile));
        Assert.IsFalse(File.Exists(Path.Combine(cleanDir, "normal.tmp")));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_JunctionAsRoot_SkippedAndTargetUntouched()
    {
        using var temp = new TempDir();
        var targetDir = temp.Combine("Target");
        Directory.CreateDirectory(targetDir);
        var targetFile = Path.Combine(targetDir, "target.tmp");
        File.WriteAllText(targetFile, new string('t', 100));

        var junctionRoot = temp.Combine("JunctionRoot");
        if (!CreateJunction(junctionRoot, targetDir))
        {
            return; // Junctions not available in this environment.
        }

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-junction-root", false, @"%TEMP%\JunctionRoot", ", \"patterns\": [\"*.tmp\"], \"recursive\": true");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-junction-root" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.AreEqual(0, item.BytesCleaned);
        Assert.IsTrue(item.FilesSkipped >= 1);
        Assert.IsTrue(File.Exists(targetFile));
        Assert.IsTrue(Directory.Exists(targetDir));
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_JunctionInAncestorChain_SkippedAndTargetUntouched()
    {
        using var temp = new TempDir();
        var realDir = temp.Combine("Real");
        var cleanTarget = Path.Combine(realDir, "CleanTarget");
        Directory.CreateDirectory(cleanTarget);
        var targetFile = Path.Combine(cleanTarget, "target.tmp");
        File.WriteAllText(targetFile, new string('t', 100));

        var container = temp.Combine("Container");
        Directory.CreateDirectory(container);
        var junction = Path.Combine(container, "Link");
        if (!CreateJunction(junction, realDir))
        {
            return; // Junctions not available in this environment.
        }

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-junction-ancestor", false, @"%TEMP%\Container\Link\CleanTarget", ", \"patterns\": [\"*.tmp\"], \"recursive\": true");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-junction-ancestor" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.AreEqual(0, item.BytesCleaned);
        Assert.IsTrue(item.FilesSkipped >= 1);
        Assert.IsTrue(File.Exists(targetFile));
        Assert.IsTrue(Directory.Exists(cleanTarget));
    }

    [TestMethod]
    public async Task Cleaner_NonAdminItem_SkippedWithNoteAndFilesUntouched()
    {
        using var temp = new TempDir();
        var adminDir = temp.Combine("AdminTest");
        Directory.CreateDirectory(adminDir);
        var file = Path.Combine(adminDir, "file.txt");
        File.WriteAllText(file, "data");

        var drive = GetTempDrive();
        var platform = new FakePlatform
        {
            IsAdmin = false,
            EnvironmentVariables = { ["TEMP"] = temp.Path },
        };
        var manifest = FilesItem("test-admin", true, @"%TEMP%\AdminTest");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-admin" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Skipped, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("administrator", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public async Task Cleaner_DriveFilter_SkipsLocationsOnUnselectedDrives()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("CleanTest");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 100));

        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-temp", false, @"%TEMP%\CleanTest");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        // Request drive Z but temp is on drive C.
        var request = new CleanRequest(new[] { "Z" }, new[] { "test-temp" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Skipped, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("drive is not selected", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(File.Exists(Path.Combine(cleanDir, "a.tmp")));
    }

    [TestMethod]
    public async Task Cleaner_MissingLocator_SkippedWithNote()
    {
        var drive = GetTempDrive();
        var platform = new FakePlatform { SteamRoot = null };
        var manifest = $$"""
            {
              "id": "test-steam",
              "titleKey": "Item.test-steam.Title",
              "descriptionKey": "Item.test-steam.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": false,
              "handler": "files",
              "parameters": {
                "locator": "steam",
                "locations": [ { "path": "appcache" } ]
              }
            }
            """;
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-steam" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Skipped, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("steam", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_CustomFolders_CreatesSyntheticItemLastAndKeepsFolders()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("CleanTest");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 10));

        var customDir = temp.Combine("Custom");
        var customSub = Path.Combine(customDir, "sub");
        Directory.CreateDirectory(customSub);
        File.WriteAllText(Path.Combine(customDir, "file.dat"), new string('c', 1234));
        File.WriteAllText(Path.Combine(customSub, "nested.dat"), new string('d', 66));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-temp", false, @"%TEMP%\CleanTest");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-temp" }, new[] { customDir });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(2, result.Items.Count);
        Assert.AreEqual("test-temp", result.Items[0].ItemId);
        Assert.AreEqual("custom-folders", result.Items[1].ItemId);
        var custom = result.Items[1];
        Assert.AreEqual(CleanItemStatus.Completed, custom.Status);
        Assert.AreEqual(2, custom.FilesCleaned);
        Assert.AreEqual(1300, custom.BytesCleaned);
        Assert.IsFalse(File.Exists(Path.Combine(customDir, "file.dat")));
        Assert.IsFalse(File.Exists(Path.Combine(customSub, "nested.dat")));
        Assert.IsTrue(Directory.Exists(customDir));
        Assert.IsTrue(Directory.Exists(customSub));
    }

    [TestMethod]
    public async Task Cleaner_Dedupe_OnlyFirstItemCleansSharedFiles()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("Dedupe");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "shared.tmp"), new string('x', 100));
        File.WriteAllText(Path.Combine(cleanDir, "second.tmp"), new string('y', 200));

        var manifest = FilesItem("item-first", false, @"%TEMP%\Dedupe", ", \"patterns\": [\"*.tmp\"], \"recursive\": true")
            + ",\n"
            + FilesItem("item-second", false, @"%TEMP%\Dedupe", ", \"patterns\": [\"*.tmp\"], \"recursive\": true");

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "item-first", "item-second" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(2, result.Items.Count);
        var first = result.Items.First(i => i.ItemId == "item-first");
        var second = result.Items.First(i => i.ItemId == "item-second");
        Assert.AreEqual(2, first.FilesCleaned);
        Assert.AreEqual(300, first.BytesCleaned);
        Assert.AreEqual(0, second.FilesCleaned);
        Assert.AreEqual(0, second.BytesCleaned);
        Assert.AreEqual(300, result.TotalBytesCleaned);
        Assert.AreEqual(2, result.TotalFilesCleaned);
        Assert.IsFalse(File.Exists(Path.Combine(cleanDir, "shared.tmp")));
        Assert.IsFalse(File.Exists(Path.Combine(cleanDir, "second.tmp")));
    }

    [TestMethod]
    public async Task Cleaner_Progress_ReportsStartAndEndPerItem()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("Progress");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 10));

        var customDir = temp.Combine("CustomProgress");
        Directory.CreateDirectory(customDir);
        File.WriteAllText(Path.Combine(customDir, "b.dat"), new string('y', 10));

        var manifest = FilesItem("item-a", false, @"%TEMP%\Progress", ", \"patterns\": [\"*.tmp\"]")
            + ",\n"
            + FilesItem("item-b", false, @"%TEMP%\Progress", ", \"patterns\": [\"*.tmp\"]");

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "item-a", "item-b" }, new[] { customDir });
        var progress = new ListProgress<CleanProgress>();

        var result = await cleaner.CleanAsync(request, progress);

        Assert.AreEqual(3, result.Items.Count);
        Assert.AreEqual(6, progress.Reports.Count);
        Assert.IsFalse(progress.Reports[0].Completed);
        Assert.IsTrue(progress.Reports[1].Completed);
        Assert.IsFalse(progress.Reports[2].Completed);
        Assert.IsTrue(progress.Reports[3].Completed);
        Assert.IsFalse(progress.Reports[4].Completed);
        Assert.IsTrue(progress.Reports[5].Completed);
        Assert.AreEqual("item-a", progress.Reports[0].ItemId);
        Assert.AreEqual("custom-folders", progress.Reports[4].ItemId);
        Assert.AreEqual(3, progress.Reports[0].ItemCount);
        Assert.AreEqual(1, progress.Reports[0].ItemIndex);
        Assert.AreEqual(3, progress.Reports[4].ItemIndex);
    }

    [TestMethod]
    public async Task Cleaner_Cancellation_ThrowsOperationCanceled()
    {
        using var temp = new TempDir();
        var cleanDir = temp.Combine("Cancel");
        Directory.CreateDirectory(cleanDir);
        File.WriteAllText(Path.Combine(cleanDir, "a.tmp"), new string('x', 10));

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var manifest = FilesItem("test-cancel", false, @"%TEMP%\Cancel", ", \"patterns\": [\"*.tmp\"]");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "test-cancel" });

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            await cleaner.CleanAsync(request, null, cts.Token);
            Assert.Fail("Expected OperationCanceledException.");
        }
        catch (OperationCanceledException)
        {
        }
        Assert.IsTrue(File.Exists(Path.Combine(cleanDir, "a.tmp")));
    }

    [TestMethod]
    public async Task Cleaner_BrowserCache_DeletesCacheFiles()
    {
        using var temp = new TempDir();
        var localAppData = temp.Combine("LocalAppData");
        var cacheDir = Path.Combine(localAppData, "Google", "Chrome", "User Data", "Default", "Cache");
        Directory.CreateDirectory(cacheDir);
        var cacheFile = Path.Combine(cacheDir, "f_000001");
        File.WriteAllText(cacheFile, new string('x', 512));
        var otherFile = Path.Combine(localAppData, "Google", "Chrome", "User Data", "Default", "Preferences");
        File.WriteAllText(otherFile, "{}");

        var manifest = $$"""
            {
              "id": "browser-cache",
              "titleKey": "Item.browser-cache.Title",
              "descriptionKey": "Item.browser-cache.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": false,
              "handler": "browserCache",
              "parameters": { "providers": ["chrome"], "target": "cache" }
            }
            """;

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["LOCALAPPDATA"] = localAppData } };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { drive }, new[] { "browser-cache" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(1, item.FilesCleaned);
        Assert.AreEqual(512, item.BytesCleaned);
        Assert.IsFalse(File.Exists(cacheFile));
        Assert.IsTrue(File.Exists(otherFile));
    }

    [TestMethod]
    public async Task Cleaner_RecycleBin_EmptiesEachSelectedDrive()
    {
        var manifest = $$"""
            {
              "id": "recycle-bin",
              "titleKey": "Item.recycle-bin.Title",
              "descriptionKey": "Item.recycle-bin.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": false,
              "handler": "recycleBin",
              "parameters": {}
            }
            """;

        var platform = new FakePlatform();
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C", "D" }, new[] { "recycle-bin" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(0, item.BytesCleaned);
        Assert.AreEqual(1, item.FilesCleaned);
        Assert.AreEqual(2, platform.EmptyRecycleBinCalls.Count);
        CollectionAssert.AreEqual(new[] { "C:\\", "D:\\" }, platform.EmptyRecycleBinCalls);
        Assert.IsTrue(item.Notes.Count > 0);
    }

    [TestMethod]
    public async Task Cleaner_RecycleBin_Failure_ReportsFailedWithNote()
    {
        var manifest = $$"""
            {
              "id": "recycle-bin",
              "titleKey": "Item.recycle-bin.Title",
              "descriptionKey": "Item.recycle-bin.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": false,
              "handler": "recycleBin",
              "parameters": {}
            }
            """;

        var platform = new FakePlatform();
        platform.RecycleBinEmptyResults["C"] = RecycleBinEmptyResult.Failure("Access denied");
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "recycle-bin" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Failed, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("Access denied", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_Dism_Success_RunsExpectedCommand()
    {
        var manifest = $$"""
            {
              "id": "winsxs-outdated",
              "titleKey": "Item.winsxs.Title",
              "descriptionKey": "Item.winsxs.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "dism",
              "parameters": { "resetBase": true }
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 0, "The operation completed successfully.", ""));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "winsxs-outdated" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(0, item.BytesCleaned);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("DISM component cleanup completed", StringComparison.OrdinalIgnoreCase)));
        Assert.AreEqual(1, platform.ProcessCalls.Count);
        Assert.AreEqual("dism.exe", platform.ProcessCalls[0].FileName);
        Assert.AreEqual("/Online /Cleanup-Image /StartComponentCleanup /ResetBase", platform.ProcessCalls[0].Arguments);
        Assert.AreEqual(TimeSpan.FromMinutes(60), platform.ProcessCalls[0].Timeout);
    }

    [TestMethod]
    public async Task Cleaner_Dism_WithoutResetBase_OmitsFlag()
    {
        var manifest = $$"""
            {
              "id": "winsxs-outdated",
              "titleKey": "Item.winsxs.Title",
              "descriptionKey": "Item.winsxs.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "dism",
              "parameters": { "resetBase": false }
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 0, "ok", ""));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "winsxs-outdated" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(CleanItemStatus.Completed, result.Items[0].Status);
        Assert.AreEqual("/Online /Cleanup-Image /StartComponentCleanup", platform.ProcessCalls[0].Arguments);
    }

    [TestMethod]
    public async Task Cleaner_Dism_Failure_ReportsFailedWithOutput()
    {
        var manifest = $$"""
            {
              "id": "winsxs-outdated",
              "titleKey": "Item.winsxs.Title",
              "descriptionKey": "Item.winsxs.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "dism",
              "parameters": { "resetBase": false }
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 740, "Some output", "Access is denied"));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "winsxs-outdated" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Failed, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_Dism_NonWindows_Fails()
    {
        var manifest = $$"""
            {
              "id": "winsxs-outdated",
              "titleKey": "Item.winsxs.Title",
              "descriptionKey": "Item.winsxs.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "dism",
              "parameters": { "resetBase": false }
            }
            """;

        var platform = new FakePlatform { IsWindowsOS = false };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "winsxs-outdated" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(CleanItemStatus.Failed, result.Items[0].Status);
        Assert.AreEqual(0, platform.ProcessCalls.Count);
    }

    [TestMethod]
    public async Task Cleaner_Appx_RemovesOnlyUnregisteredPackageDirectories()
    {
        using var temp = new TempDir();
        var programFiles = temp.Combine("ProgramFiles");
        var windowsApps = Path.Combine(programFiles, "WindowsApps");
        var registeredDir = Path.Combine(windowsApps, "Registered.App_1.0.0.0_x64__abc");
        var leftoverDir = Path.Combine(windowsApps, "Leftover.App_1.0.0.0_x64__abc");
        Directory.CreateDirectory(registeredDir);
        Directory.CreateDirectory(leftoverDir);
        var registeredFile = Path.Combine(registeredDir, "app.dll");
        var leftoverFile = Path.Combine(leftoverDir, "stale.dll");
        File.WriteAllText(registeredFile, "registered");
        File.WriteAllText(leftoverFile, new string('x', 128));

        var manifest = $$"""
            {
              "id": "invalid-appx-packages",
              "titleKey": "Item.appx.Title",
              "descriptionKey": "Item.appx.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "appx",
              "parameters": {}
            }
            """;

        var platform = new FakePlatform
        {
            EnvironmentVariables = { ["PROGRAMFILES"] = programFiles },
        };
        platform.ProcessResults.Add(new ProcessResult(true, 0, "Registered.App_1.0.0.0_x64__abc\r\n", ""));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { GetTempDrive() }, new[] { "invalid-appx-packages" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.AreEqual(1, item.FilesCleaned);
        Assert.AreEqual(128, item.BytesCleaned);
        Assert.IsFalse(File.Exists(leftoverFile));
        Assert.IsTrue(File.Exists(registeredFile));
        Assert.AreEqual("powershell.exe", platform.ProcessCalls[0].FileName);
        StringAssert.Contains(platform.ProcessCalls[0].Arguments, "Get-AppxPackage -AllUsers");
        Assert.AreEqual(TimeSpan.FromMinutes(2), platform.ProcessCalls[0].Timeout);
    }

    [TestMethod]
    public async Task Cleaner_Appx_ProcessFailure_Fails()
    {
        var manifest = $$"""
            {
              "id": "invalid-appx-packages",
              "titleKey": "Item.appx.Title",
              "descriptionKey": "Item.appx.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "appx",
              "parameters": {}
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 1, "", "PowerShell failed"));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "invalid-appx-packages" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Failed, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("PowerShell failed", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_Powercfg_Success_RunsExpectedCommand()
    {
        var manifest = $$"""
            {
              "id": "hibernation-file",
              "titleKey": "Item.hibernate.Title",
              "descriptionKey": "Item.hibernate.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "powercfg",
              "parameters": { "action": "turnOffHibernation" }
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 0, "", ""));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "hibernation-file" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Completed, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("Hibernation turned off", StringComparison.OrdinalIgnoreCase)));
        Assert.AreEqual(1, platform.ProcessCalls.Count);
        Assert.AreEqual("powercfg.exe", platform.ProcessCalls[0].FileName);
        Assert.AreEqual("/hibernate off", platform.ProcessCalls[0].Arguments);
        Assert.AreEqual(TimeSpan.FromMinutes(2), platform.ProcessCalls[0].Timeout);
    }

    [TestMethod]
    public async Task Cleaner_Powercfg_Failure_ReportsFailed()
    {
        var manifest = $$"""
            {
              "id": "hibernation-file",
              "titleKey": "Item.hibernate.Title",
              "descriptionKey": "Item.hibernate.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "powercfg",
              "parameters": { "action": "turnOffHibernation" }
            }
            """;

        var platform = new FakePlatform();
        platform.ProcessResults.Add(new ProcessResult(true, 1, "", "Unable to perform operation"));
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "hibernation-file" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Failed, item.Status);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("Unable to perform operation", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_CustomFolderManifestItem_IsSkippedWithNote()
    {
        var manifest = $$"""
            {
              "id": "custom-folder",
              "titleKey": "Item.custom.Title",
              "descriptionKey": "Item.custom.Description",
              "risk": "safe",
              "defaultSelected": true,
              "requiresAdmin": false,
              "handler": "customFolder",
              "parameters": {}
            }
            """;

        var platform = new FakePlatform();
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { "C" }, new[] { "custom-folder" });

        var result = await cleaner.CleanAsync(request);

        var item = result.Items[0];
        Assert.AreEqual(CleanItemStatus.Skipped, item.Status);
        Assert.AreEqual(0, item.FilesCleaned);
        Assert.IsTrue(item.Notes.Any(n => n.Contains("Custom folder", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Cleaner_ItemOrder_FollowsManifestNotRequestOrder()
    {
        using var temp = new TempDir();
        var dirA = temp.Combine("OrderA");
        var dirB = temp.Combine("OrderB");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        File.WriteAllText(Path.Combine(dirA, "a.tmp"), new string('a', 10));
        File.WriteAllText(Path.Combine(dirB, "b.tmp"), new string('b', 20));

        var manifest = FilesItem("first", false, @"%TEMP%\OrderA", ", \"patterns\": [\"*.tmp\"]")
            + ",\n"
            + FilesItem("second", false, @"%TEMP%\OrderB", ", \"patterns\": [\"*.tmp\"]");

        var drive = GetTempDrive();
        var platform = new FakePlatform { EnvironmentVariables = { ["TEMP"] = temp.Path } };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        // Request in reverse order; result must still follow manifest order.
        var request = new CleanRequest(new[] { drive }, new[] { "second", "first" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(2, result.Items.Count);
        Assert.AreEqual("first", result.Items[0].ItemId);
        Assert.AreEqual("second", result.Items[1].ItemId);
    }

    [TestMethod]
    public async Task Cleaner_FilesHandler_ItemFailureDoesNotAbortOtherItems()
    {
        using var temp = new TempDir();
        var dir = temp.Combine("Continue");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.tmp"), new string('a', 10));

        var manifest = FilesItem("good", false, @"%TEMP%\Continue", ", \"patterns\": [\"*.tmp\"]")
            + ",\n"
            + $$"""
            {
              "id": "bad-powercfg",
              "titleKey": "Item.bad.Title",
              "descriptionKey": "Item.bad.Description",
              "risk": "advanced",
              "defaultSelected": false,
              "requiresAdmin": false,
              "handler": "powercfg",
              "parameters": { "action": "turnOffHibernation" }
            }
            """;

        var platform = new FakePlatform
        {
            EnvironmentVariables = { ["TEMP"] = temp.Path },
            ProcessResults = { new ProcessResult(true, 1, "", "boom") },
        };
        var cleaner = new CleanupCleaner(LoadManifest(manifest), platform);
        var request = new CleanRequest(new[] { GetTempDrive() }, new[] { "bad-powercfg", "good" });

        var result = await cleaner.CleanAsync(request);

        Assert.AreEqual(2, result.Items.Count);
        Assert.AreEqual("good", result.Items[0].ItemId);
        Assert.AreEqual(CleanItemStatus.Completed, result.Items[0].Status);
        Assert.AreEqual(1, result.Items[0].FilesCleaned);
        Assert.AreEqual("bad-powercfg", result.Items[1].ItemId);
        Assert.AreEqual(CleanItemStatus.Failed, result.Items[1].Status);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    private static bool CreateJunction(string linkPath, string targetPath)
    {
        try
        {
            using var process = new System.Diagnostics.Process();
            process.StartInfo.FileName = "cmd.exe";
            process.StartInfo.Arguments = $"/c mklink /J \"{linkPath}\" \"{targetPath}\"";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.Start();
            process.WaitForExit(10000);
            return process.ExitCode == 0 && Directory.Exists(linkPath);
        }
        catch
        {
            return false;
        }
    }
}

[TestClass]
public sealed class RestorePointServiceTests
{
    [TestMethod]
    public void RestorePointResult_Success_CarriesMessage()
    {
        var result = RestorePointResult.Success("Restore point created.");

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("Restore point created.", result.Message);
    }

    [TestMethod]
    public void RestorePointResult_Failure_CarriesMessage()
    {
        var result = RestorePointResult.Failure("Something went wrong.");

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual("Something went wrong.", result.Message);
    }

    [TestMethod]
    public void WindowsRestorePointService_NonWindows_ReturnsFailureWithoutThrowing()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            Assert.Inconclusive("This assertion inspects the non-Windows fallback.");
        }

        var service = new WindowsRestorePointService();

        var result = service.TryCreate("WinScrub");

        Assert.IsNotNull(result);
        Assert.IsFalse(result.Succeeded);
        Assert.IsTrue(result.Message.Length > 0);
    }

    [TestMethod]
    public void WindowsRestorePointService_ImplementsInterface()
    {
        IRestorePointService service = new WindowsRestorePointService();

        Assert.IsNotNull(service);
    }
}
