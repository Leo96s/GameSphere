namespace GameSphere_desktop.Sync;

/// <summary>What the app reads of the account, to show it. Every failure is an <see cref="ApiException"/>.</summary>
public interface ILibrarySite
{
    Task<LinkedPc> CheckAsync(CancellationToken cancellationToken);

    Task<SitePage> LibraryPageAsync(int page, CancellationToken cancellationToken);

    Task<SiteGame> GameAsync(int gameId, CancellationToken cancellationToken);

    Task<SiteGameAchievements> AchievementsAsync(int gameId, CancellationToken cancellationToken);

    /// <summary>The last achievements earned, in any game, the newest first.</summary>
    Task<IReadOnlyList<SiteRecentAchievement>> RecentAchievementsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SiteGeneralAchievement>> GeneralAchievementsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SiteMedal>> MedalsAsync(CancellationToken cancellationToken);

    Task<SiteProgress> ProgressAsync(CancellationToken cancellationToken);

    Task<byte[]> OwnCoverAsync(string coverUrl, CancellationToken cancellationToken);
}
