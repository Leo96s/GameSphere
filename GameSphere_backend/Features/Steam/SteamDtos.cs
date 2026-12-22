using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Steam;

/// <summary>A game in the Steam account of a user, with the time played in minutes.</summary>
public sealed record SteamGame(int AppId, string Name, int Minutes);

/// <summary>An achievement as Steam describes it in one language. The icons are only their identifiers.</summary>
public sealed record SteamSchemaAchievement(string ApiName, string? Name, string? Description, bool IsHidden, string? Icon, string? IconGray);

/// <summary>An achievement that an account has, with the unix time when it was unlocked.</summary>
public sealed record SteamUnlock(string ApiName, long UnlockTime);

/// <summary>A game that can be chosen in the interface.</summary>
public sealed record SteamGameDto(int AppId, string Name, int Minutes, bool IsInLibrary);

public sealed class SteamImportRequest
{
    public const int MaxGames = 100;

    [Required, MinLength(1), MaxLength(MaxGames)]
    public List<int>? AppIds { get; set; }
}

/// <summary>Skipped games were already in the library.</summary>
public sealed record SteamImportDto(int Added, int Skipped);

/// <summary>
/// <c>PendingGames</c> are the games whose reading has not started. 0 does not mean that the reading finished,
/// and failed ones that wait are not counted.
/// </summary>
public sealed record SteamStatusDto(bool IsAvailable, bool IsLinked, DateTime? SyncedAt, int PendingGames);

public sealed record SteamLinkDto(string Url);

public sealed record SteamSyncDto(int Updated);
