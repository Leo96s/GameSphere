using GameSphere_desktop.Saves;

namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : ILibrarySite
{
    private const int MaxPageBytes = 4 * 1024 * 1024;
    private const int MaxAchievementsBytes = 8 * 1024 * 1024;
    private const int MaxCoverBytes = 6 * 1024 * 1024;

    /// <summary><see cref="SiteDataRules.PageSize"/> games, by title, so that the pages do not move while they are read.</summary>
    public async Task<SitePage> LibraryPageAsync(int page, CancellationToken cancellationToken) =>
        await ReadAsync<SitePage, SitePage>(
            $"/api/library?sort=title&page={page}&pageSize={SiteDataRules.PageSize}", SiteDataRules.Clean, cancellationToken);

    public async Task<SiteGame> GameAsync(int gameId, CancellationToken cancellationToken) =>
        await ReadAsync<SiteGame, SiteGame>(
            $"/api/library/{gameId}", game => SiteDataRules.Clean(game) is { } found && found.Id == gameId ? found : null,
            cancellationToken);

    public Task<SiteGameAchievements> AchievementsAsync(int gameId, CancellationToken cancellationToken) =>
        ReadAsync<SiteGameAchievements, SiteGameAchievements>(
            $"/api/library/{gameId}/achievements", SiteDataRules.Clean, cancellationToken);

    public Task<IReadOnlyList<SiteRecentAchievement>> RecentAchievementsAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SiteRecentAchievement>, IReadOnlyList<SiteRecentAchievement>>(
            "/api/library/achievements/recent", SiteDataRules.CleanRecent, cancellationToken);

    public Task<IReadOnlyList<SiteGeneralAchievement>> GeneralAchievementsAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SiteGeneralAchievement>, IReadOnlyList<SiteGeneralAchievement>>(
            "/api/library/achievements/general", SiteDataRules.CleanGeneral, cancellationToken);

    public Task<IReadOnlyList<SiteMedal>> MedalsAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SiteMedal>, IReadOnlyList<SiteMedal>>("/api/library/medals", SiteDataRules.CleanMedals, cancellationToken);

    public Task<SiteProgress> ProgressAsync(CancellationToken cancellationToken) =>
        ReadAsync<SiteProgress, SiteProgress>("/api/library/progress", SiteDataRules.Clean, cancellationToken);

    /// <param name="coverUrl">As in <see cref="SiteGame.CoverUrl"/>.</param>
    public async Task<byte[]> OwnCoverAsync(string coverUrl, CancellationToken cancellationToken)
    {
        if (SiteDataRules.OwnCoverKey(coverUrl) is null)
        {
            throw new ArgumentException("Not a cover of the person.", nameof(coverUrl));
        }

        var image = await SendAsync(HttpMethod.Get, $"/api{coverUrl}", null, CurrentKey(), Repeat.Always, cancellationToken);
        return image.Length > 0 ? image : throw new ApiException(ApiFailure.Server);
    }

    private async Task<TResult> ReadAsync<TAnswer, TResult>(
        string path, Func<TAnswer, TResult?> clean, CancellationToken cancellationToken)
        where TAnswer : class
        where TResult : class
    {
        TResult? result = null;
        await SendAsync<TAnswer>(HttpMethod.Get, path, null, CurrentKey(), Repeat.Always,
            answer => (result = clean(answer)) is not null, cancellationToken);
        return result!;
    }

    // A page has 48 long descriptions and reviews, and JSON can use six bytes for one letter.
    private static int AnswerLimit(string path) =>
        path.StartsWith("/api/library?", StringComparison.Ordinal) ? MaxPageBytes
        : path.Contains("/cover/", StringComparison.Ordinal) ? MaxCoverBytes
        : path.EndsWith("/achievements", StringComparison.Ordinal) ? MaxAchievementsBytes
        : path.EndsWith("/content", StringComparison.Ordinal) ? (int)SaveRules.MaxBytes
        : MaxAnswerBytes;
}
