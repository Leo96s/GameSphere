using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Steam;

/// <summary>A game in the Steam account of a user, with the time played in minutes.</summary>
public sealed record SteamGame(int AppId, string Name, int Minutes);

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

public sealed record SteamStatusDto(bool IsAvailable, bool IsLinked, DateTime? SyncedAt);

public sealed record SteamLinkDto(string Url);

public sealed record SteamSyncDto(int Updated);
