namespace GameSphere_desktop.Sync;

/// <summary>What the app asks of the site about the hours of the stores. Every failure is an <see cref="ApiException"/>.</summary>
public interface IStoreSite
{
    /// <summary>Asks the site to read Steam again.</summary>
    /// <returns>How many games changed.</returns>
    Task<int> SyncSteamAsync(CancellationToken cancellationToken);

    /// <summary>The total that a store has of a game. Sending it again changes nothing.</summary>
    /// <param name="store"><c>epic</c> or <c>heroic</c>.</param>
    /// <returns>The hours of the game after it.</returns>
    Task<SitePlayTime> SendStoreHoursAsync(int gameId, string store, int minutes, CancellationToken cancellationToken);

    Task RemoveEpicHoursAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken);
}
