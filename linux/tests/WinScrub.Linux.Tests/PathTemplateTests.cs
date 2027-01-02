using WinScrub.Linux.Core.Runtime;
using WinScrub.Linux.Core.Safety;

namespace WinScrub.Linux.Tests;

public class PathTemplateTests
{
    [Theory]
    [InlineData("")]
    [InlineData("relative/path")]
    [InlineData("$HOME/../x")]
    [InlineData("$HOME/")]
    [InlineData("$EVIL/x")]
    [InlineData("$HOME/x/$XDG_CACHE_HOME")]
    [InlineData("~/.cache")]
    [InlineData("/var/log/")]
    [InlineData("$HOME/x//y")]
    public void Invalid_templates_are_rejected(string template)
    {
        Assert.Throws<SafetyException>(() => PathTemplate.Validate(template));
    }

    [Theory]
    [InlineData("$HOME/.cache")]
    [InlineData("$XDG_CACHE_HOME/app")]
    [InlineData("/var/log")]
    [InlineData("$HOME/.cache/*/Cache")]
    public void Valid_templates_are_accepted(string template)
    {
        Assert.NotEmpty(PathTemplate.Validate(template));
    }

    [Fact]
    public void Home_variable_expands_to_the_environment_value()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());
        var target = workspace.WriteFile("home/testroot/a.tmp");

        var expanded = PathTemplate.Expand("$HOME/testroot/a.tmp", context);

        Assert.Equal(new[] { target }, expanded);
    }

    [Fact]
    public void Xdg_cache_variable_uses_the_environment_override()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());
        var target = workspace.WriteFile("home/.cache/app/file");

        var expanded = PathTemplate.Expand("$XDG_CACHE_HOME/app/file", context);

        Assert.Equal(new[] { target }, expanded);
    }

    [Fact]
    public void Wildcard_matches_directories_but_not_symbolic_links()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());
        var real = workspace.WriteFile("home/.cache/app/one/Cache/x");
        workspace.WriteFile("home/.cache/app/two/Other/y");
        var link = Path.Combine(workspace.PathOf("home/.cache/app"), "linked");
        if (!TryCreateDirectoryLink(link, workspace.PathOf("home/.cache/app/two")))
        {
            return;
        }

        var expanded = PathTemplate.Expand("$XDG_CACHE_HOME/app/*/Cache", context);

        Assert.Contains(Path.GetDirectoryName(real)!, expanded);
        Assert.DoesNotContain(expanded, path => path.Contains("linked", StringComparison.Ordinal));
    }

    [Fact]
    public void Literal_segment_that_is_a_symbolic_link_is_dropped()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());
        workspace.WriteFile("home/real/file");
        workspace.WriteFile("home/.cache/app/marker");
        var link = Path.Combine(workspace.PathOf("home/.cache/app"), "link");
        if (!TryCreateDirectoryLink(link, workspace.PathOf("home/real")))
        {
            return;
        }

        var expanded = PathTemplate.Expand("$XDG_CACHE_HOME/app/link/file", context);

        Assert.Empty(expanded);
    }

    [Fact]
    public void Xdg_runtime_dir_must_be_set_to_be_used()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());

        Assert.Throws<SafetyException>(() => PathTemplate.Expand("$XDG_RUNTIME_DIR/app", context));
    }

    [Fact]
    public void Missing_paths_do_not_produce_expansions()
    {
        using var workspace = new TempWorkspace();
        var context = ExpansionContext.Create(workspace.CreateEnvironment());

        var expanded = PathTemplate.Expand("$HOME/does-not-exist/file", context);

        Assert.Single(expanded);
        Assert.False(File.Exists(expanded[0]));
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
