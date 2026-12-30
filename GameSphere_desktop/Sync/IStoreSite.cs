using GameSphere_desktop.Records;

namespace GameSphere_desktop.Sync;

/// <summary>What the app asks of the site about the hours of the stores. Every failure is an <see cref="ApiException"/>.</summary>
public interface IStoreSite
{
    /// <summary>Asks the site to read Steam again.</summary>
    /// <returns>How many games changed.</returns>
    Task<int> SyncSteamAsync(CancellationToken cancellationToken);

    /// <summary>The total that a store has of a game. Sending it again changes nothing.</summary>
    /// <param name="store"><c>epic</c>, <c>heroic</c> or <c>steam-shortcut</c>.</param>
    /// <returns>The hours of the game after it.</returns>
    Task<SitePlayTime> SendStoreHoursAsync(int gameId, string store, int minutes, CancellationToken cancellationToken);

    /// <summary>
    /// The time that Steam counted under the official game that a program added from outside says it is. The site only takes
    /// it when the catalogue says that this number is the game.
    /// </summary>
    Task<SitePlayTime> SendOfficialSteamHoursAsync(int gameId, int steamAppId, int minutes, CancellationToken cancellationToken);

    Task RemoveEpicHoursAsync(CancellationToken cancellationToken);

    /// <summary>What the record of a game on this PC says was earned. Sending it again changes nothing.</summary>
    Task<SteamRecordAnswer> SendSteamRecordAsync(
        int gameId, int steamAppId, IReadOnlyList<RecordedAchievement> achievements, CancellationToken cancellationToken);

    Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken);
}
