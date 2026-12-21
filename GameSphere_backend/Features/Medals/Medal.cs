using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Medals;

public enum MedalFamily
{
    Games,
    Hours,
    Achievements,
    HardAchievements,
    Genre,
}

/// <summary>A medal for the whole library, with the goals of bronze, silver and gold.</summary>
/// <param name="Id">For a genre medal, the genre.</param>
public sealed record Medal(string Id, MedalFamily Family, IReadOnlyList<int> Goals)
{
    public static readonly IReadOnlyList<Medal> All =
    [
        new("games", MedalFamily.Games, [5, 15, 40]),
        new("hours", MedalFamily.Hours, [50, 200, 1000]),
        new("achievements", MedalFamily.Achievements, [10, 50, 150]),
        new("hard", MedalFamily.HardAchievements, [3, 15, 50]),
        .. GameGenres.All.Order(StringComparer.Ordinal).Select(genre => new Medal(genre, MedalFamily.Genre, [3, 8, 20])),
    ];
}

/// <param name="Tier">0 without a medal, then 1 bronze, 2 silver and 3 gold.</param>
public sealed record MedalDto(string Id, long Value, int Tier, IReadOnlyList<int> Goals)
{
    public static MedalDto From(Medal medal, long value) => new(medal.Id, value, medal.Goals.Count(goal => value >= goal), medal.Goals);
}
