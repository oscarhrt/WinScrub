using WinScrub.Linux.Core.Runtime;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Tests;

public class PathGuardTests
{
    private static PathGuard CreateGuard(TempWorkspace workspace) =>
        new(ExpansionContext.Create(workspace.CreateEnvironment()));

    [Fact]
    public void Filesystem_root_is_never_a_cleanup_root()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);

        Assert.Throws<SafetyException>(() => guard.ValidateRoot("/"));
        Assert.Throws<SafetyException>(() => guard.ValidateFilter("/"));
    }

    [Fact]
    public void Home_and_its_ancestors_are_never_cleanup_roots()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);

        Assert.Throws<SafetyException>(() => guard.ValidateRoot(workspace.Home));
        Assert.Throws<SafetyException>(() => guard.ValidateRoot(workspace.Root));
    }

    [Fact]
    public void Pseudo_filesystems_are_rejected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);

        Assert.Throws<SafetyException>(() => guard.ValidateRoot("/proc/self"));
        Assert.Throws<SafetyException>(() => guard.ValidateRoot("/sys"));
        Assert.Throws<SafetyException>(() => guard.ValidateRoot("/dev/shm"));
    }

    [Fact]
    public void Winscrub_state_directories_are_protected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);

        Assert.Throws<SafetyException>(() => guard.ValidateRoot(workspace.StateDirectory));
        Assert.Throws<SafetyException>(() => guard.ValidateRoot(Path.Combine(workspace.CacheHome, "winscrub")));
        Assert.Throws<SafetyException>(() => guard.ValidateRoot(workspace.ConfigDirectory));
    }

    [Fact]
    public void Valid_root_inside_home_is_accepted()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        var root = workspace.PathOf("home/testroot");
        Directory.CreateDirectory(root);

        Assert.Equal(root, guard.ValidateRoot(root));
    }

    [Fact]
    public void Candidate_outside_the_root_is_rejected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        var root = workspace.PathOf("home/testroot");
        Directory.CreateDirectory(root);
        var outside = workspace.WriteFile("home/other/file.tmp");

        Assert.False(guard.TryValidateCandidate(root, outside, out _, out var reason));
        Assert.Contains("escapes", reason, StringComparison.Ordinal);
        Assert.False(guard.TryValidateCandidate(root, Path.Combine(root, "..", "other", "file.tmp"), out _, out reason));
        Assert.Contains("escapes", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Candidate_inside_a_protected_directory_is_rejected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        var protectedFile = workspace.WriteFile("home/.cache/winscrub/data.bin");

        Assert.False(guard.TryValidateCandidate(workspace.CacheHome, protectedFile, out _, out var reason));
        Assert.Contains("WinScrub", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Candidate_through_a_symbolic_link_is_rejected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        var root = workspace.PathOf("home/testroot");
        Directory.CreateDirectory(root);
        var outside = workspace.WriteFile("home/other/target.tmp");
        var link = Path.Combine(root, "link");
        if (!TryCreateFileLink(link, outside))
        {
            return;
        }

        Assert.False(guard.TryValidateCandidate(root, link, out _, out var reason));
        Assert.Contains("symbolic link", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Candidate_inside_the_root_is_accepted()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        var root = workspace.PathOf("home/testroot");
        Directory.CreateDirectory(root);
        var file = workspace.WriteFile("home/testroot/a.tmp");

        Assert.True(guard.TryValidateCandidate(root, file, out var normalized, out var reason));
        Assert.Equal(file, normalized);
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void Symbolic_link_root_is_rejected()
    {
        using var workspace = new TempWorkspace();
        var guard = CreateGuard(workspace);
        workspace.WriteFile("home/real/a.tmp");
        var link = workspace.PathOf("home/linkroot");
        if (!TryCreateDirectoryLink(link, workspace.PathOf("home/real")))
        {
            return;
        }

        Assert.Throws<SafetyException>(() => guard.ValidateRoot(link));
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
}
