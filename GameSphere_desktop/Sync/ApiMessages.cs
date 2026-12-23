namespace GameSphere_desktop.Sync;

/// <summary>A pairing that waits for the person. Its text form leaves the codes out.</summary>
public sealed record PairingStarted(string DeviceCode, string UserCode, int ExpiresInSeconds, int IntervalSeconds)
{
    public override string ToString() => nameof(PairingStarted);
}

/// <summary>This PC as the server knows it.</summary>
public sealed record LinkedPc(int Id, string Name);

public sealed record GameToMatch(string Title, int? SteamAppId);

public sealed record CatalogMatch(int CatalogId, string Title, string? CoverUrl, int? ReleaseYear);

/// <summary><see cref="GameId"/> only exists when the game is already in the library.</summary>
public sealed record MatchedGame(int? GameId, CatalogMatch? Match, IReadOnlyList<CatalogMatch> Candidates);

public sealed record GameToImport(string Title, int? CatalogId, int? SteamAppId, int? Minutes);

public sealed record ImportedGame(int GameId, bool IsNew);
