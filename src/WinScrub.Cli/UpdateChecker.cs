using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WinScrub.Cli;

/// <summary>
/// Information returned by the GitHub Releases API for the latest stable release.
/// </summary>
internal sealed class ReleaseInfo
{
    public string TagName { get; set; } = "";

    public string HtmlUrl { get; set; } = "";

    public string PublishedAt { get; set; } = "";
}

/// <summary>
/// Fetches the latest release. Abstracted so tests never touch the network.
/// </summary>
internal interface IReleaseClient
{
    Task<ReleaseInfo> GetLatestAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Reads the latest release of the public WinScrub repository from the GitHub API.
/// </summary>
internal sealed class GitHubReleaseClient : IReleaseClient
{
    public const string LatestReleaseUrl = "https://api.github.com/repos/oscarhrt/WinScrub/releases/latest";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    private readonly string userAgent;

    public GitHubReleaseClient(string userAgent)
    {
        this.userAgent = userAgent ?? throw new ArgumentNullException(nameof(userAgent));
    }

    public async Task<ReleaseInfo> GetLatestAsync(CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(DefaultTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");

        try
        {
            using var response = await client.SendAsync(request, linked.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"GitHub returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new HttpRequestException("The GitHub response was not a JSON object.");
            }

            return new ReleaseInfo
            {
                TagName = ReadString(root, "tag_name"),
                HtmlUrl = ReadString(root, "html_url"),
                PublishedAt = ReadString(root, "published_at"),
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutSource.IsCancellationRequested)
        {
            throw new TimeoutException("The update check timed out after 15 seconds.");
        }
    }

    private static string ReadString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }
}

/// <summary>
/// A parsed semantic version. A missing prerelease is stable and compares higher than any
/// prerelease of the same major/minor/patch triple.
/// </summary>
internal readonly struct VersionNumber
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

    public override string ToString()
    {
        var text = Major.ToString(CultureInfo.InvariantCulture)
            + "." + Minor.ToString(CultureInfo.InvariantCulture)
            + "." + Patch.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrEmpty(Prerelease))
        {
            text += "-" + Prerelease;
        }

        return text;
    }
}

/// <summary>
/// Minimal semantic version parsing and comparison for update checks. A leading "v" and
/// build metadata after "+" are ignored.
/// </summary>
internal static class SemVer
{
    public static bool TryParse(string? text, out VersionNumber version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text!.Trim();
        if (value.Length > 0 && (value[0] == 'v' || value[0] == 'V'))
        {
            value = value.Substring(1);
        }

        var plus = value.IndexOf('+');
        if (plus >= 0)
        {
            value = value.Substring(0, plus);
        }

        string? prerelease = null;
        var dash = value.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = value.Substring(dash + 1);
            value = value.Substring(0, dash);
        }

        var parts = value.Split('.');
        if (parts.Length < 1 || parts.Length > 3)
        {
            return false;
        }

        var numbers = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 0)
            {
                return false;
            }

            numbers[i] = number;
        }

        version = new VersionNumber(numbers[0], numbers[1], numbers[2], prerelease);
        return true;
    }

    public static int Compare(VersionNumber left, VersionNumber right)
    {
        var result = left.Major.CompareTo(right.Major);
        if (result != 0)
        {
            return result;
        }

        result = left.Minor.CompareTo(right.Minor);
        if (result != 0)
        {
            return result;
        }

        result = left.Patch.CompareTo(right.Patch);
        if (result != 0)
        {
            return result;
        }

        var leftPre = !string.IsNullOrEmpty(left.Prerelease);
        var rightPre = !string.IsNullOrEmpty(right.Prerelease);
        if (!leftPre && rightPre)
        {
            return 1;
        }

        if (leftPre && !rightPre)
        {
            return -1;
        }

        if (leftPre && rightPre)
        {
            return string.CompareOrdinal(left.Prerelease, right.Prerelease);
        }

        return 0;
    }

    public static bool IsNewer(string latest, string current)
    {
        return TryParse(latest, out var latestVersion)
            && TryParse(current, out var currentVersion)
            && Compare(latestVersion, currentVersion) > 0;
    }
}
