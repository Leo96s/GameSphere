using System.ComponentModel.DataAnnotations;
using GameSphere_backend.Features.Achievements;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>A closed list: anything else that is sent is ignored.</summary>
public sealed class RocketLeagueMatchRequest
{
    [Required]
    public DateTimeOffset? EndedAt { get; set; }

    [Required]
    public bool? Won { get; set; }

    public bool Overtime { get; set; }

    /// <summary>The person left before the end, so it is not won.</summary>
    public bool Left { get; set; }

    [Range(0, 100)]
    public int Goals { get; set; }

    [Range(0, 200)]
    public int Shots { get; set; }

    [Range(0, 100)]
    public int Assists { get; set; }

    [Range(0, 200)]
    public int Saves { get; set; }

    [Range(0, 200)]
    public int Demos { get; set; }

    [Range(0, 5000)]
    public int Touches { get; set; }

    [Range(0, 20_000)]
    public int Score { get; set; }

    [Range(0, 10_000)]
    public int Playlist { get; set; }

    /// <summary>How many times each feat happened. Unknown names are ignored.</summary>
    [MaxLength(40)]
    public Dictionary<string, int>? Feats { get; set; }
}

/// <summary>Replaces all the typed totals. Without any, they are deleted.</summary>
public sealed class RocketLeagueCareerRequest
{
    public const int Max = 1_000_000;

    [Range(0, Max)]
    public int? Wins { get; set; }

    [Range(0, Max)]
    public int? Goals { get; set; }

    [Range(0, Max)]
    public int? Mvps { get; set; }

    [Range(0, Max)]
    public int? Saves { get; set; }

    [Range(0, Max)]
    public int? Shots { get; set; }

    [Range(0, Max)]
    public int? Assists { get; set; }
}

/// <param name="Written">Null when the owner did not type it.</param>
/// <param name="Matches">Everything that the matches of the app have.</param>
/// <param name="Total">The typed number and the matches after it, or all the matches.</param>
public sealed record RocketLeagueTotalDto(int? Written, long Matches, long Total, DateTime? WrittenAt);

public sealed record RocketLeagueTotalsDto(
    RocketLeagueTotalDto Wins, RocketLeagueTotalDto Goals, RocketLeagueTotalDto Mvps, RocketLeagueTotalDto Saves,
    RocketLeagueTotalDto Shots, RocketLeagueTotalDto Assists, RocketLeagueTotalDto Demos, RocketLeagueTotalDto OvertimeWins,
    RocketLeagueTotalDto HatTricks, RocketLeagueTotalDto EpicSaves);

public sealed record RocketLeagueLastMatchDto(
    DateTime EndedAt, bool Won, bool Overtime, int Goals, int Shots, int Assists, int Saves, int Demos, int Score, bool Mvp,
    bool Left);

/// <param name="Matches">How many matches the app counted.</param>
/// <param name="Since">When the first of them ended.</param>
public sealed record RocketLeagueDto(RocketLeagueTotalsDto Totals, int Matches, DateTime? Since, RocketLeagueLastMatchDto? LastMatch);

public sealed record RocketLeagueMatchDto(IReadOnlyList<AchievementDto> Unlocked);

public sealed record RocketLeagueCareerDto(RocketLeagueDto Career, IReadOnlyList<AchievementDto> Unlocked);
