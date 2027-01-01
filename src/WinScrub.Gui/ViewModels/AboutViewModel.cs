using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using WinScrub.Gui.Helpers;
using WinScrub.Gui.Services;

namespace WinScrub.Gui.ViewModels;

/// <summary>
/// One update-check result row: whether a new release exists and the release URL.
/// </summary>
public sealed class UpdateCheckOutcome
{
    public UpdateCheckOutcome(bool succeeded, bool updateAvailable, string? latestVersion, string? releaseUrl, string? error)
    {
        Succeeded = succeeded;
        UpdateAvailable = updateAvailable;
        LatestVersion = latestVersion;
        ReleaseUrl = releaseUrl;
        Error = error;
    }

    public bool Succeeded { get; }

    public bool UpdateAvailable { get; }

    public string? LatestVersion { get; }

    public string? ReleaseUrl { get; }

    public string? Error { get; }
}

/// <summary>
/// View state for the about page: version info, links, update checks.
/// </summary>
public sealed class AboutViewModel : ObservableObject
{
    private readonly GuiAppServices services;
    private string versionText;
    private string updateStatusText = "";
    private string? updateUrl;
    private bool isChecking;

    public AboutViewModel(GuiAppServices services)
    {
        this.services = services;
        versionText = UiStrings.Format("About.Version", CoreInfoVersion());
    }

    public string VersionText
    {
        get => versionText;
        private set => SetProperty(ref versionText, value);
    }

    public string UpdateStatusText
    {
        get => updateStatusText;
        private set => SetProperty(ref updateStatusText, value);
    }

    public string? UpdateUrl
    {
        get => updateUrl;
        private set => SetProperty(ref updateUrl, value);
    }

    public bool IsChecking
    {
        get => isChecking;
        private set => SetProperty(ref isChecking, value);
    }

    public event Action<UpdateCheckOutcome>? CheckCompleted;

    private static string CoreInfoVersion()
    {
        var assembly = typeof(AboutViewModel).Assembly;
        var info = System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly);
        return info?.InformationalVersion ?? assembly.GetName().Version?.ToString() ?? "";
    }

    /// <summary>
    /// Runs one update check against the GitHub releases API. When disabled in settings,
    /// a disabled notice is reported instead.
    /// </summary>
    public void CheckForUpdates(bool manual)
    {
        if (IsChecking)
        {
            return;
        }

        if (!services.Settings.UpdateCheckEnabled)
        {
            UpdateStatusText = UiStrings.Get("About.UpdateCheckDisabled");
            CheckCompleted?.Invoke(new UpdateCheckOutcome(false, false, null, null, null));
            return;
        }

        IsChecking = true;
        UpdateStatusText = UiStrings.Get("About.Checking");
        var currentVersion = CoreInfoVersion();
        Task.Run(async () =>
        {
            UpdateCheckOutcome outcome;
            try
            {
                var client = new GitHubReleaseClient("WinScrub/" + currentVersion);
                var release = await client.GetLatestAsync(System.Threading.CancellationToken.None).ConfigureAwait(false);
                var newer = SemVer.IsNewer(release.TagName, currentVersion);
                outcome = new UpdateCheckOutcome(true, newer, release.TagName, release.HtmlUrl, null);
            }
            catch (Exception ex)
            {
                outcome = new UpdateCheckOutcome(false, false, null, null, ex.Message);
            }

            return outcome;
        }).ContinueWith(t =>
        {
            IsChecking = false;
            var outcome = t.Result;
            if (outcome.Succeeded)
            {
                if (outcome.UpdateAvailable)
                {
                    UpdateStatusText = UiStrings.Format("About.LatestVersion", outcome.LatestVersion ?? "");
                    UpdateUrl = outcome.ReleaseUrl;
                }
                else
                {
                    UpdateStatusText = UiStrings.Format("About.UpToDate", outcome.LatestVersion ?? "");
                }
            }
            else
            {
                UpdateStatusText = string.Format(
                    CultureInfo.CurrentCulture, UiStrings.Get("About.CheckFailed"), outcome.Error ?? "");
            }

            CheckCompleted?.Invoke(outcome);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public void RefreshTexts()
    {
        VersionText = UiStrings.Format("About.Version", CoreInfoVersion());
    }
}

/// <summary>
/// Minimal GitHub releases client for the GUI (the CLI one is internal to that project).
/// </summary>
public sealed class GitHubReleaseClient
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/oscarhrt/WinScrub/releases/latest";

    private readonly string userAgent;

    public GitHubReleaseClient(string userAgent)
    {
        this.userAgent = userAgent;
    }

    public async Task<ReleaseInfo> GetLatestAsync(System.Threading.CancellationToken token)
    {
        using var http = new System.Net.Http.HttpClient();
        http.Timeout = TimeSpan.FromSeconds(15);
        http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.GetAsync(LatestReleaseUrl, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return ParseRelease(json);
    }

    public static ReleaseInfo ParseRelease(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var root = document.RootElement;
        var tagName = root.TryGetProperty("tag_name", out var tag) ? tag.GetString() ?? "" : "";
        var htmlUrl = root.TryGetProperty("html_url", out var url) ? url.GetString() ?? "" : "";
        string? publishedAt = null;
        if (root.TryGetProperty("published_at", out var published) && published.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            publishedAt = published.GetString();
        }

        return new ReleaseInfo(tagName, htmlUrl, publishedAt);
    }
}

/// <summary>
/// One GitHub release as needed by the update dialog.
/// </summary>
public sealed class ReleaseInfo
{
    public ReleaseInfo(string tagName, string htmlUrl, string? publishedAt)
    {
        TagName = tagName;
        HtmlUrl = htmlUrl;
        PublishedAt = publishedAt;
    }

    public string TagName { get; }

    public string HtmlUrl { get; }

    public string? PublishedAt { get; }
}

/// <summary>
/// Semantic version comparisons used to decide whether a release is newer.
/// </summary>
public static class SemVer
{
    public static bool IsNewer(string latest, string current)
    {
        var a = TryParse(latest, out var latestVersion) ? latestVersion : default;
        var b = TryParse(current, out var currentVersion) ? currentVersion : default;
        return Compare(a, b) > 0;
    }

    public static bool TryParse(string? text, out VersionNumber version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text!.Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring(1);
        }

        var dash = value.IndexOf('-');
        string? prerelease = null;
        if (dash >= 0)
        {
            prerelease = value.Substring(dash + 1);
            value = value.Substring(0, dash);
        }

        var parts = value.Split('.');
        if (parts.Length == 0 || parts.Length > 3)
        {
            return false;
        }

        var numbers = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }

        version = new VersionNumber(numbers[0], numbers[1], parts.Length > 2 ? numbers[2] : 0, prerelease);
        return true;
    }

    public static int Compare(VersionNumber left, VersionNumber right)
    {
        if (left.Major != right.Major)
        {
            return left.Major.CompareTo(right.Major);
        }

        if (left.Minor != right.Minor)
        {
            return left.Minor.CompareTo(right.Minor);
        }

        if (left.Patch != right.Patch)
        {
            return left.Patch.CompareTo(right.Patch);
        }

        if (left.Prerelease is null && right.Prerelease is null)
        {
            return 0;
        }

        if (left.Prerelease is null)
        {
            return 1;
        }

        if (right.Prerelease is null)
        {
            return -1;
        }

        return string.Compare(left.Prerelease, right.Prerelease, StringComparison.Ordinal);
    }
}

/// <summary>
/// Parsed semantic version (major.minor.patch[-prerelease]).
/// </summary>
public struct VersionNumber
{
    public VersionNumber(int major, int minor, int patch, string? prerelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    public string? Prerelease { get; }
}
