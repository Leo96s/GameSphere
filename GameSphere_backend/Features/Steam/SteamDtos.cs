namespace GameSphere_backend.Features.Steam;

/// <summary>A game in the Steam account of a user, with the time played in minutes.</summary>
public sealed record SteamGame(int AppId, string Name, int Minutes);

public sealed record SteamStatusDto(bool IsAvailable, bool IsLinked, DateTime? SyncedAt);

public sealed record SteamLinkDto(string Url);

public sealed record SteamSyncDto(int Updated);
