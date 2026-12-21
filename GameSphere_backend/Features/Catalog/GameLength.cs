namespace GameSphere_backend.Features.Catalog;

/// <summary>
/// How long players take, in minutes: only the story, at a normal pace, and to complete everything.
/// Any of them can be missing.
/// </summary>
public sealed record GameTimes(int? Story, int? Normal, int? Complete)
{
    private const int MaxMinutes = 100_000 * 60;

    /// <summary>Players send these numbers to IGDB, so a longer part than the whole is a mistake and is left out.</summary>
    public static GameTimes From(long? storySeconds, long? normalSeconds, long? completeSeconds)
    {
        var (story, normal, complete) = (ToMinutes(storySeconds), ToMinutes(normalSeconds), ToMinutes(completeSeconds));
        complete = complete < normal || complete < story ? null : complete;
        return new GameTimes(story > normal ? null : story, normal, complete);
    }

    public int? Longest => Complete ?? Normal ?? Story;

    private static int? ToMinutes(long? seconds) => seconds is > 0 and { } value ? (int)Math.Clamp(value / 60, 1, MaxMinutes) : null;
}

/// <summary>An expansion or DLC, with the time it adds.</summary>
public sealed record CatalogAddOn(string Name, int Minutes);

public sealed record GameLengthDto(
    int? StoryMinutes, int? NormalMinutes, int? CompleteMinutes, bool IsEndless, IReadOnlyList<CatalogAddOn> AddOns)
{
    /// <summary>Null when nothing is known about the length, not even an add-on.</summary>
    public static GameLengthDto? From(CatalogGame? game) =>
        game is null || (!game.IsEndless && game.NormalMinutes is null && game.StoryMinutes is null && game.CompleteMinutes is null && game.AddOns.Count == 0)
            ? null
            : new GameLengthDto(game.StoryMinutes, game.NormalMinutes, game.CompleteMinutes, game.IsEndless, game.AddOns);
}

/// <summary>
/// Games played for years that IGDB does not mark as massively multiplayer. Taken by hand from IGDB,
/// with its identifiers.
/// </summary>
public static class EndlessGames
{
    public static readonly IReadOnlySet<int> Ids = new HashSet<int>
    {
        115, // League of Legends
        891, // Team Fortress 2
        1879, // Terraria
        1905, // Fortnite
        2903, // Warframe
        2963, // Dota 2
        3278, // Garry's Mod
        7046, // Factorio
        7360, // Rainbow Six Siege
        11198, // Rocket League
        17269, // Roblox
        18866, // Dead by Daylight
        19130, // Civilization VI
        27789, // PUBG: Battlegrounds
        114795, // Apex Legends
        119277, // Genshin Impact
        125174, // Overwatch
        126459, // Valorant
        178282, // Honkai: Star Rail
        202956, // Wuthering Waves
        242408, // Counter-Strike 2
        250616, // Helldivers 2
        266382, // Football Manager 2024
        294041, // Marvel Rivals
    };
}
