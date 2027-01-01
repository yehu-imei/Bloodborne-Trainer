using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BloodborneTrainer.Services;

public enum UpdateCheckOutcome
{
    UpToDate,
    UpdateAvailable,
    NoReleaseFound,
    Failed
}

public sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, string LatestTag, string ReleaseUrl);

public static class UpdateCheckerService
{
    public const string TrainerBuildVersion = "Build.2027.01.01";
    public const string TrainerTagVersion = "Build.2027.01.01";
    public const string AuthorName = "yehu-imei";
    public const string AuthorProfileUrl = "https://github.com/yehu-imei";
    public const string RepoUrl = "https://github.com/yehu-imei/Bloodborne-Trainer";
    public const string ReleasesPageUrl = "https://github.com/yehu-imei/Bloodborne-Trainer/releases";
    public const string ReleasesLatestApi = "https://api.github.com/repos/yehu-imei/Bloodborne-Trainer/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Bloodborne-Trainer/Build.2027.01.01");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage resp = await Http.GetAsync(ReleasesLatestApi, ct).ConfigureAwait(false);
            if ((int)resp.StatusCode == 404)
                return new UpdateCheckResult(UpdateCheckOutcome.NoReleaseFound, TrainerTagVersion, ReleasesPageUrl);

            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);

            string tag = doc.RootElement.TryGetProperty("tag_name", out JsonElement tagEl)
                ? (tagEl.GetString() ?? string.Empty).Trim()
                : string.Empty;
            string htmlUrl = doc.RootElement.TryGetProperty("html_url", out JsonElement urlEl)
                ? (urlEl.GetString() ?? ReleasesPageUrl)
                : ReleasesPageUrl;

            if (string.IsNullOrEmpty(tag))
                return new UpdateCheckResult(UpdateCheckOutcome.NoReleaseFound, TrainerTagVersion, htmlUrl);

            if (IsRemoteNewer(tag, TrainerTagVersion))
                return new UpdateCheckResult(UpdateCheckOutcome.UpdateAvailable, tag, htmlUrl);

            return new UpdateCheckResult(UpdateCheckOutcome.UpToDate, tag, htmlUrl);
        }
        catch
        {
            return new UpdateCheckResult(UpdateCheckOutcome.Failed, string.Empty, ReleasesPageUrl);
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private static bool IsRemoteNewer(string remoteTag, string localTag)
    {
        if (TryParseVersion(remoteTag, out Version? remoteVer) && TryParseVersion(localTag, out Version? localVer))
            return remoteVer > localVer;
        return !string.Equals(remoteTag.TrimStart('v', 'V'), localTag.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseVersion(string tag, out Version? version)
    {
        string cleaned = tag.Trim();
        if (cleaned.StartsWith("Build.", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned.Substring("Build.".Length);
        cleaned = cleaned.TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(cleaned, out version);
    }
}
