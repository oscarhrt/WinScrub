namespace WinScrub.Tests;

using System;
using System.Threading;
using WinScrub.Core.Platform;

[TestClass]
public sealed class WindowsPlatformTests
{
    private static WindowsPlatform Create()
    {
        var platform = new WindowsPlatform();
        if (!platform.IsWindows)
        {
            Assert.Inconclusive("These assertions inspect real Windows state.");
        }

        return platform;
    }

    [TestMethod]
    public void IsWindows_DoesNotThrow()
    {
        var platform = new WindowsPlatform();
        _ = platform.IsWindows;
        _ = platform.IsAdministrator;
    }

    [TestMethod]
    public void GetEnvironmentVariable_ReadsBackTheValue()
    {
        var platform = Create();
        string? original = Environment.GetEnvironmentVariable("WinScrub_Platform_Test_Var");
        const string value = "WinScrub-Platform-Test";

        try
        {
            Environment.SetEnvironmentVariable("WinScrub_Platform_Test_Var", value);
            Assert.AreEqual(value, platform.GetEnvironmentVariable("WinScrub_Platform_Test_Var"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WinScrub_Platform_Test_Var", original);
        }
    }

    [TestMethod]
    public void GetDrive_CurrentSystemDrive_IsReady()
    {
        var platform = Create();
        string systemDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        string letter = systemDrive.TrimEnd('\\', '/');

        var drive = platform.GetDrive(letter);

        Assert.IsNotNull(drive, $"Expected system drive {letter} to be ready.");
        Assert.AreEqual(letter.TrimEnd(':').ToUpperInvariant(), drive.Letter);
        Assert.IsTrue(drive.TotalBytes > 0);
        Assert.IsTrue(drive.FreeBytes >= 0);
    }

    [TestMethod]
    public void GetDrive_AcceptsTrailingSeparatorsAndLowercase()
    {
        var platform = Create();
        string systemDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\', '/');
        string letter = systemDrive.Substring(0, 1);

        Assert.IsNotNull(platform.GetDrive(letter.ToLowerInvariant()));
        Assert.IsNotNull(platform.GetDrive(letter + ":"));
        Assert.IsNotNull(platform.GetDrive(letter + ":\\"));
        Assert.IsNotNull(platform.GetDrive(letter + ":/"));
    }

    [TestMethod]
    public void GetDrive_MissingOrInvalid_ReturnsNull()
    {
        var platform = Create();

        Assert.IsNull(platform.GetDrive("9"));
        Assert.IsNull(platform.GetDrive(""));
        Assert.IsNull(platform.GetDrive(" "));
        Assert.IsNull(platform.GetDrive("XY"));
        Assert.IsNull(platform.GetDrive("C:\\foo"));
        Assert.IsNull(platform.GetDrive("1"));
    }

    [TestMethod]
    public void QueryRecycleBin_CurrentSystemDrive_DoesNotThrow()
    {
        var platform = Create();
        string systemDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";

        var state = platform.QueryRecycleBin(systemDrive);

        Assert.IsNotNull(state);
        Assert.IsTrue(state.Succeeded || state.Error is not null);
        if (state.Succeeded)
        {
            Assert.IsTrue(state.SizeBytes >= 0);
            Assert.IsTrue(state.ItemCount >= 0);
        }
    }

    [TestMethod]
    public void QueryRecycleBin_EmptyRoot_ReturnsFailure()
    {
        var platform = Create();

        var state = platform.QueryRecycleBin(" ");

        Assert.IsFalse(state.Succeeded);
        Assert.IsNotNull(state.Error);
    }

    [TestMethod]
    public void ResolveLocator_UnknownLocator_ReturnsNull()
    {
        var platform = Create();

        Assert.IsNull(platform.ResolveLocator("no-such-locator"));
        Assert.IsNull(platform.ResolveLocator("steamx"));
    }

    [TestMethod]
    public void RunProcess_Echo_ReturnsOutput()
    {
        var platform = Create();

        var result = platform.RunProcess(
            "cmd.exe",
            "/c echo WinScrub-Process-Test",
            TimeSpan.FromSeconds(30),
            CancellationToken.None);

        Assert.IsTrue(result.Started);
        Assert.IsTrue(result.Succeeded, $"Exit code {result.ExitCode}: {result.Error}");
        StringAssert.Contains(result.Output, "WinScrub-Process-Test");
    }

    [TestMethod]
    public void RunProcess_NonZeroExit_ReportsExitCode()
    {
        var platform = Create();

        var result = platform.RunProcess(
            "cmd.exe",
            "/c exit 3",
            TimeSpan.FromSeconds(30),
            CancellationToken.None);

        Assert.IsTrue(result.Started);
        Assert.AreEqual(3, result.ExitCode);
        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public void RunProcess_MissingExecutable_ReportsNotStarted()
    {
        var platform = Create();

        var result = platform.RunProcess(
            "WinScrub-No-Such-Executable.exe",
            string.Empty,
            TimeSpan.FromSeconds(10),
            CancellationToken.None);

        Assert.IsFalse(result.Started);
        Assert.AreEqual(-1, result.ExitCode);
        Assert.IsFalse(string.IsNullOrWhiteSpace(result.Error));
    }

    [TestMethod]
    public void RunProcess_Timeout_KillsAndReportsTimedOut()
    {
        var platform = Create();

        var result = platform.RunProcess(
            "cmd.exe",
            "/c ping -n 20 127.0.0.1 > nul",
            TimeSpan.FromMilliseconds(300),
            CancellationToken.None);

        Assert.IsTrue(result.Started);
        Assert.IsTrue(result.TimedOut);
        Assert.AreEqual(-1, result.ExitCode);
        Assert.IsFalse(result.Succeeded);
    }

    [TestMethod]
    public void RunProcess_Cancelled_ThrowsOperationCanceled()
    {
        var platform = Create();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        Assert.Throws<OperationCanceledException>(() => platform.RunProcess(
            "cmd.exe",
            "/c ping -n 20 127.0.0.1 > nul",
            TimeSpan.FromSeconds(30),
            cts.Token));
    }
}
