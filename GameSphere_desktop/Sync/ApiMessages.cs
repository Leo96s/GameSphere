namespace GameSphere_desktop.Sync;

/// <summary>A pairing that waits for the person. Its text form leaves the codes out.</summary>
public sealed record PairingStarted(string DeviceCode, string UserCode, int ExpiresInSeconds, int IntervalSeconds)
{
    public override string ToString() => nameof(PairingStarted);
}

/// <summary>This PC as the server knows it.</summary>
public sealed record LinkedPc(int Id, string Name)
{
    /// <summary>Who the PC belongs to, when the server says it.</summary>
    public SiteAccount? Account { get; init; }
}

public sealed record GameToMatch(string Title, int? SteamAppId);

public sealed record CatalogMatch(int CatalogId, string Title, string? CoverUrl, int? ReleaseYear);

/// <summary><see cref="GameId"/> only exists when the game is already in the library.</summary>
public sealed record MatchedGame(int? GameId, CatalogMatch? Match, IReadOnlyList<CatalogMatch> Candidates);

public sealed record GameToImport(string Title, int? CatalogId, int? SteamAppId, int? Minutes);

public sealed record ImportedGame(int GameId, bool IsNew);

/// <summary>An achievement that something sent has just won.</summary>
public sealed record UnlockedAchievement(int Id, int Xp);

public sealed record SteamRecordAnswer(IReadOnlyList<UnlockedAchievement> Earned, int Ignored);

/// <summary>The hours of a game in the site.</summary>
public sealed record SitePlayTime(int? Minutes);

public sealed record SessionAnswer(IReadOnlyList<UnlockedAchievement> Unlocked, SitePlayTime? PlayTime = null);

public sealed record UploadedSave(IReadOnlyList<UnlockedAchievement> Unlocked);

/// <summary>A version of a save that the server has.</summary>
public sealed record ServerSave(
    int Version, string FileName, long SizeBytes, DateTimeOffset UploadedAt, int Id = 0, string? Reader = null);

public sealed record MatchAnswer(IReadOnlyList<UnlockedAchievement> Unlocked);
