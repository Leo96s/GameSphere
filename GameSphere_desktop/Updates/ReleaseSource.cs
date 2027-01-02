using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Velopack;
using Velopack.Sources;

namespace GameSphere_desktop.Updates;

/// <summary>
/// The releases of the app in the public repository, without a token. The repository also has releases of the site, and
/// the source of Velopack only sees the ten newest of all.
/// </summary>
public sealed partial class ReleaseSource(string repository, IFileDownloader downloader)
    : GithubSource(repository, accessToken: null, prerelease: true, downloader)
{
    // Each one has its index downloaded, and only full packages are published.
    private const int MostRead = 3;
    private const double ListLimitMinutes = 0.5;

    protected override async Task<GithubRelease[]> GetReleases(bool includePrereleases)
    {
        var page = new Uri(GetApiBaseUrl(RepoUri), $"repos{RepoUri.AbsolutePath}/releases?per_page=100&page=1");
        var json = await Downloader.DownloadString(page.ToString(), GetRequestHeaders("application/vnd.github+json"), ListLimitMinutes);
        var releases = JsonSerializer.Deserialize(json, PlainJson.Default.ReleaseArray) ?? [];
        return
        [
            .. releases
                .Where(release => release is { Draft: false, PublishedAt: not null } && Tag().IsMatch(release.TagName ?? string.Empty))
                // One badly made tag is left out, never the whole list.
                .Select(release => SemanticVersion.TryParse(Tag().Match(release!.TagName!).Groups[1].Value, out var version)
                    ? (Release: release!, Version: version)
                    : default)
                .Where(found => found.Release is not null)
                .OrderByDescending(found => found.Version)
                .Take(MostRead)
                .Select(found => Of(found.Release)),
        ];
    }

    private static GithubRelease Of(Release release) => new()
    {
        Name = release.TagName,
        Prerelease = release.Prerelease,
        PublishedAt = release.PublishedAt,
        Assets =
        [
            .. (release.Assets ?? [])
                .Where(asset => asset?.BrowserDownloadUrl?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == true)
                .Select(asset => new GithubReleaseAsset { Name = asset!.Name, BrowserDownloadUrl = asset.BrowserDownloadUrl }),
        ],
    };

    [GeneratedRegex(@"^desktop-v(\d{1,6}\.\d{1,6}\.\d{1,6}(?:-[0-9A-Za-z.-]{1,40})?)$")]
    private static partial Regex Tag();

    internal sealed record Release(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("published_at")] DateTime? PublishedAt,
        [property: JsonPropertyName("assets")] Asset?[]? Assets);

    internal sealed record Asset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl);
}

/// <summary>As the rest of the app: the proxy of the system and no cookies.</summary>
public sealed class NoCookieDownloader : HttpClientFileDownloader
{
    protected override HttpClientHandler CreateHttpClientHandler()
    {
        var handler = base.CreateHttpClientHandler();
        handler.UseCookies = false;
        return handler;
    }
}
