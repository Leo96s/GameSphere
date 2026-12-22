using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Medals;

/// <summary>A medal for the whole library, with the goals of bronze, silver, gold, platinum, diamond, epic, legendary and unique.</summary>
/// <param name="Id">For a genre medal, the genre, followed by "Hours" for the one of hours.</param>
/// <param name="Group">The section of the page where it is shown.</param>
/// <param name="Value">How much of it the library has.</param>
public sealed record Medal(string Id, string Group, IReadOnlyList<int> Goals, Func<LibraryFacts, long> Value)
{
    public static readonly IReadOnlyList<Medal> All =
    [
        new("games", "library", [5, 15, 40, 100, 250, 500, 1000, 2000], facts => facts.Games.Count),
        new("finished", "library", [1, 5, 15, 40, 100, 250, 500, 1000], Count(game => game.Finished)),
        new("years", "library", [3, 8, 15, 25, 35, 40, 45, 50],
            facts => facts.Games.Where(game => game.Released is not null).Select(game => game.Released!.Value.Year).Distinct().Count()),

        new("hours", "hours", [50, 200, 1000, 2500, 10_000, 20_000, 50_000, 100_000], Hours(_ => true)),
        new("singleGame", "hours", [25, 100, 250, 1000, 5000, 7500, 10_000, 20_000], facts => facts.Games.Select(game => game.Minutes).DefaultIfEmpty().Max() / 60),
        new("games10h", "hours", [3, 10, 25, 75, 200, 400, 750, 1500], Count(game => game.Minutes >= 10 * 60)),
        new("games50h", "hours", [1, 5, 15, 40, 100, 200, 400, 750], Count(game => game.Minutes >= 50 * 60)),
        new("games100h", "hours", [1, 3, 10, 25, 75, 150, 300, 500], Count(game => game.Minutes >= 100 * 60)),
        new("endlessHours", "hours", [50, 200, 500, 2000, 5000, 10_000, 20_000, 50_000], Hours(game => game.IsEndless)),

        new("story", "dedication", [1, 5, 15, 40, 100, 250, 500, 1000], Count(game => Reached(game, game.StoryMinutes))),
        new("complete", "dedication", [1, 3, 10, 25, 75, 150, 300, 500], Count(game => Reached(game, game.CompleteMinutes))),

        new("before2000", "eras", [1, 3, 8, 20, 50, 100, 200, 400], Released(1, 1999)),
        new("years2000", "eras", [1, 5, 10, 25, 60, 120, 250, 500], Released(2000, 2009)),
        new("years2010", "eras", [3, 8, 20, 50, 120, 250, 500, 1000], Released(2010, 2019)),
        new("years2020", "eras", [3, 10, 25, 60, 150, 300, 600, 1000], Released(2020, 9999)),

        new("achievements", "achievements", [10, 50, 150, 500, 2000, 5000, 10_000, 25_000], facts => facts.Completed.Values.Sum()),
        new("hard", "achievements", [3, 15, 50, 150, 500, 1500, 5000, 10_000],
            AtLeast(AchievementDifficulty.Hard)),
        new("epic", "achievements", [1, 5, 15, 50, 150, 400, 1000, 2500], AtLeast(AchievementDifficulty.Epic)),
        new("fullCard", "achievements", [1, 3, 10, 25, 75, 150, 300, 500], Count(game => game.FullCard)),
        new("level", "achievements", [5, 10, 25, 50, 100, 150, 200, 300], facts => facts.Level),

        new("saves", "saves", [1, 3, 10, 25, 60, 120, 250, 500], Count(game => game.HasReadSave)),

        .. GameGenres.All.Order(StringComparer.Ordinal).SelectMany(genre => new Medal[]
        {
            new(genre, "genres", [3, 8, 20, 50, 120, 250, 500, 1000], Count(game => game.Genres.Contains(genre))),
            new($"{genre}Hours", "genres", [25, 100, 300, 1000, 3000, 7500, 15_000, 30_000], Hours(game => game.Genres.Contains(genre))),
        }),

        Common("shooter", "styles", "shooter"),
        // Not "tactical": on IGDB nearly all of its games are shooters, and real strategy games also have "strategy".
        Common("strategy", "styles",
            "strategy", "real-time-strategy-rts", "turn-based-strategy-tbs", "4x-explore-expand-exploit-and-exterminate"),
        Common("indie", "styles", "indie"),
        Rare("racing", "styles", "racing"),
        Rare("sport", "styles", "sport"),
        Rare("fighting", "styles", "fighting"),
        Rare("hackAndSlash", "styles", "hack-and-slash-beat-em-up"),
        Rare("cards", "styles", "card-and-board-game"),
        Rare("narrative", "styles", "visual-novel", "point-and-click"),
        Rare("arcade", "styles", "arcade", "pinball"),

        Common("openWorld", "settings", "open-world"),
        Common("fantasy", "settings", "fantasy"),
        Common("scienceFiction", "settings", "science-fiction"),
        Common("horror", "settings", "horror"),
        Common("sandbox", "settings", "sandbox"),
        Rare("historical", "settings", "historical"),
        Rare("stealth", "settings", "stealth"),
        Rare("warfare", "settings", "warfare"),
        Rare("drama", "settings", "drama"),
        Rare("comedy", "settings", "comedy"),
        Rare("mystery", "settings", "mystery"),
        Rare("business", "settings", "business"),

        new("solo", "modes", [5, 15, 40, 100, 250, 500, 1000, 2000], Tagged("single-player")),
        Common("multiplayer", "modes", "multiplayer"),
        Common("coop", "modes", "co-operative"),
        Rare("splitScreen", "modes", "split-screen"),
        Rare("mmo", "modes", "massively-multiplayer-online-mmo"),
        Rare("battleRoyale", "modes", "battle-royale"),

        Common("firstPerson", "perspectives", "first-person"),
        Common("thirdPerson", "perspectives", "third-person"),
        Common("topDown", "perspectives", "bird-view-slash-isometric"),
        Rare("sideView", "perspectives", "side-view"),
        Rare("virtualReality", "perspectives", "virtual-reality"),

        new("seriesFan", "series", [2, 3, 5, 8, 12, 16, 20, 25], Most(traits => traits.Collections)),
        // IGDB puts a series inside another, so two with exactly the same games of the library are one.
        new("seriesCollector", "series", [1, 3, 8, 15, 30, 50, 80, 120], facts => GamesBy(facts, traits => traits.Collections)
            .Where(games => games.Count() >= 2).Select(games => string.Join(',', games)).Distinct().Count()),

        new("studios", "studios", [5, 15, 40, 80, 150, 300, 500, 800], Different(traits => traits.Developers)),
        new("favouriteStudio", "studios", [2, 4, 7, 12, 20, 30, 40, 50], Most(traits => traits.Developers)),
        new("countries", "studios", [3, 7, 12, 18, 25, 30, 35, 40], Different(traits => traits.Countries)),

        new("rated80", "acclaimed", [3, 10, 25, 60, 150, 300, 500, 800], Count(game => Acclaimed(game, 80))),
        new("rated90", "acclaimed", [1, 3, 10, 25, 50, 75, 100, 150], Count(game => Acclaimed(game, 90))),
    ];

    private const int MinVotes = 10;

    private static Medal Common(string id, string group, params string[] tags) => new(id, group, [3, 8, 20, 50, 120, 250, 500, 1000], Tagged(tags));

    private static Medal Rare(string id, string group, params string[] tags) => new(id, group, [1, 4, 10, 25, 60, 120, 250, 500], Tagged(tags));

    /// <summary>Games with any of these IGDB tags.</summary>
    private static Func<LibraryFacts, long> Tagged(params string[] tags) =>
        Count(game => game.Traits?.Tags.Any(tag => tags.Contains(tag)) == true);

    /// <summary>For each number of the traits, the games that have it, by their place in the library.</summary>
    private static IEnumerable<IGrouping<int, int>> GamesBy(LibraryFacts facts, Func<CatalogTraits, IReadOnlyList<int>> numbers) =>
        facts.Games
            .SelectMany((game, index) => (game.Traits is { } traits ? numbers(traits) : []).Select(number => (number, index)))
            .GroupBy(pair => pair.number, pair => pair.index);

    private static Func<LibraryFacts, long> Different(Func<CatalogTraits, IReadOnlyList<int>> numbers) =>
        facts => GamesBy(facts, numbers).Count();

    private static Func<LibraryFacts, long> Most(Func<CatalogTraits, IReadOnlyList<int>> numbers) =>
        facts => GamesBy(facts, numbers).Select(games => games.Count()).DefaultIfEmpty().Max();

    private static bool Acclaimed(MedalGame game, double rating) =>
        game.Traits is { Votes: >= MinVotes } traits && traits.Rating >= rating;

    private static Func<LibraryFacts, long> AtLeast(AchievementDifficulty lowest) =>
        facts => facts.Completed.Where(completed => completed.Key >= lowest).Sum(completed => (long)completed.Value);

    private static Func<LibraryFacts, long> Count(Func<MedalGame, bool> counts) => facts => facts.Games.Count(counts);

    /// <summary>Rounded down only at the end, so that the minutes of several games add up.</summary>
    private static Func<LibraryFacts, long> Hours(Func<MedalGame, bool> counts) => facts => facts.Games.Where(counts).Sum(game => game.Minutes) / 60;

    private static Func<LibraryFacts, long> Released(int first, int last) =>
        Count(game => game.Released is { } date && date.Year >= first && date.Year <= last);

    /// <summary>A game without an end has nothing to reach, and an unknown time says nothing.</summary>
    private static bool Reached(MedalGame game, int? minutes) => !game.IsEndless && minutes is > 0 && game.Minutes >= minutes;
}

/// <param name="Tier">0 without a medal, then 1 bronze, 2 silver, 3 gold, 4 platinum, 5 diamond, 6 epic, 7 legendary and 8 unique.</param>
public sealed record MedalDto(string Id, string Group, long Value, int Tier, IReadOnlyList<int> Goals)
{
    public static MedalDto From(Medal medal, long value) =>
        new(medal.Id, medal.Group, value, medal.Goals.Count(goal => value >= goal), medal.Goals);
}
