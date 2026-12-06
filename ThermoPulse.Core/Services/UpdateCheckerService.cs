using System.Net.Http.Headers;
using System.Text.Json;

namespace ThermoPulse.Core.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? ReleaseUrl,
    string? ErrorMessage = null);

/// <summary>
/// Checks GitHub Releases for newer versions of ThermoPulse without telemetry.
/// </summary>
public static class UpdateCheckerService
{
    private const string LatestReleaseApi = "https://api.github.com/repos/HyMathew/ThermoPulse/releases/latest";

    private static readonly HttpClient DefaultHttp = CreateHttpClient(null);

    private static HttpClient CreateHttpClient(HttpMessageHandler? handler)
    {
        var client = handler is null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler: false);
        client.Timeout = TimeSpan.FromSeconds(5);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ThermoPulse", "1.3.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken ct = default) =>
        CheckForUpdatesAsync(currentVersion, null, ct);

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(
        string currentVersion,
        HttpMessageHandler? messageHandler,
        CancellationToken ct = default)
    {
        HttpClient client = messageHandler is null ? DefaultHttp : CreateHttpClient(messageHandler);
        try
        {
            using HttpResponseMessage resp = await client.GetAsync(LatestReleaseApi, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, currentVersion, currentVersion, null, $"HTTP {(int)resp.StatusCode}");
            }

            string json = await resp.Content.ReadAsStringAsync(ct);
            return ParseLatestReleaseJson(json, currentVersion);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, currentVersion, currentVersion, null, ex.Message);
        }
        finally
        {
            if (messageHandler is not null)
            {
                client.Dispose();
            }
        }
    }

    public static UpdateCheckResult ParseLatestReleaseJson(string json, string currentVersion)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl)
            ? tagEl.GetString() ?? currentVersion
            : currentVersion;

        string? htmlUrl = root.TryGetProperty("html_url", out JsonElement urlEl)
            ? urlEl.GetString()
            : null;

        bool newer = IsNewerVersion(currentVersion, tagName);
        return new UpdateCheckResult(newer, NormalizeTag(currentVersion), NormalizeTag(tagName), htmlUrl);
    }

    public static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        if (!TryParseSemVer(currentVersion, out Version? cur) ||
            !TryParseSemVer(candidateVersion, out Version? cand))
        {
            return false;
        }

        return cand > cur;
    }

    private static bool TryParseSemVer(string raw, out Version? version)
    {
        string clean = NormalizeTag(raw);
        int dashIdx = clean.IndexOf('-');
        if (dashIdx > 0)
        {
            clean = clean[..dashIdx];
        }
        return Version.TryParse(clean, out version);
    }

    private static string NormalizeTag(string raw) => raw.Trim().TrimStart('v', 'V');
}
