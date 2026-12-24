using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A goal of an achievement or of a medal, and the tier it counts for.</summary>
internal sealed record MedalGoal(long Target, int Tier, int? Xp);

/// <summary>What the page of the site calculates and names. It is the same as <c>medals.ts</c> there.</summary>
internal static class Medals
{
    private const int HighestTier = 9;

    public static readonly string[] Genres = ["action", "adventure", "platformer", "puzzle", "rpg", "simulation", "survival"];

    private static readonly string[] Groups =
    [
        "library", "hours", "dedication", "eras", "achievements", "saves", "genres",
        "styles", "settings", "modes", "perspectives", "series", "studios", "acclaimed",
    ];

    /// <summary>The group for the ones that the app does not know yet.</summary>
    private const string Other = "other";

    public static IEnumerable<string> AllGroups => Groups.Append(Other);

    public static string GroupOf(SiteMedal medal) => Groups.Contains(medal.Group) ? medal.Group : Other;

    public static string GroupName(Texts texts, string group) => Text(texts, "MedalFamily", group) ?? group;

    /// <summary>The plain goals of a medal are its tiers in order.</summary>
    public static IReadOnlyList<MedalGoal> GoalsOf(SiteMedal medal) => [.. medal.Goals.Select((goal, i) => new MedalGoal(goal, i + 1, null))];

    public static string TierName(Texts texts, int tier)
    {
        TextKey[] names =
        [
            TextKey.MedalTierNone, TextKey.MedalTierBronze, TextKey.MedalTierSilver, TextKey.MedalTierGold, TextKey.MedalTierPlatinum,
            TextKey.MedalTierDiamond, TextKey.MedalTierEpic, TextKey.MedalTierLegendary, TextKey.MedalTierUnique,
            TextKey.MedalTierGodGamer,
        ];
        return texts[names[Math.Clamp(tier, 0, HighestTier)]];
    }

    /// <summary>God Gamer is a name and keeps its capitals.</summary>
    public static string TierInSentence(Texts texts, int tier) =>
        tier >= HighestTier ? TierName(texts, tier) : TierName(texts, tier).ToLower(texts.Culture);

    public static string Number(Texts texts, long value) => value.ToString("N0", texts.Culture);

    /// <summary>A medal that the app does not know yet still shows, with its id and its number.</summary>
    public static string Name(Texts texts, string id)
    {
        if (GenreOf(id) is { } genre)
        {
            var name = Text(texts, "MedalGenre", genre.Name)!;
            return genre.IsHours ? texts.With(TextKey.MedalGenreHours, name) : name;
        }

        return Text(texts, "MedalName", id) ?? id;
    }

    public static string Value(Texts texts, string id, long value)
    {
        var key = GenreOf(id) is { } genre ? genre.IsHours ? "genreHours" : "genre" : id;
        return Counted(texts, "MedalValue", key, value);
    }

    public static string GeneralName(Texts texts, string id) => Text(texts, "MedalMetric", id) ?? id;

    public static string GeneralValue(Texts texts, string id, long value) => Counted(texts, "MedalGeneralValue", id, value);

    /// <summary>Their ids can be those of medals, so they have their own drawings.</summary>
    public static string GeneralMotif(string id) => id switch
    {
        "games" => "games",
        "totalHours" => "hours",
        "completeGames" => "fullCard",
        "dedicatedGames" => "games100h",
        _ => id,
    };

    /// <summary>The server gives the XP of a goal, which is that of its difficulty.</summary>
    public static AchievementDifficulty? DifficultyOf(int xp) => xp switch
    {
        50 => AchievementDifficulty.Easy,
        100 => AchievementDifficulty.Medium,
        250 => AchievementDifficulty.Hard,
        600 => AchievementDifficulty.Epic,
        1200 => AchievementDifficulty.Legendary,
        2500 => AchievementDifficulty.Unique,
        5000 => AchievementDifficulty.GodGamer,
        _ => null,
    };

    /// <summary>The next tiers within reach, one for each group so that one kind of medal does not fill the list.</summary>
    public static IReadOnlyList<SiteMedal> Closest(IEnumerable<SiteMedal> medals) =>
    [
        .. medals
            // Every account starts at level 1, so there is no progress in it yet.
            .Where(medal => medal.Value > (medal.Id == "level" ? 1 : 0) && medal.Tier < medal.Goals.Count)
            .OrderByDescending(medal => (double)medal.Value / medal.Goals[medal.Tier])
            .DistinctBy(GroupOf)
            .Take(3),
    ];

    private static (string Name, bool IsHours)? GenreOf(string id)
    {
        var isHours = id.EndsWith("Hours", StringComparison.Ordinal);
        var genre = isHours ? id[..^5] : id;
        return Genres.Contains(genre) ? (genre, isHours) : null;
    }

    private static string Counted(Texts texts, string prefix, string id, long value) =>
        Text(texts, prefix, id, value == 1 ? "One" : "Many") is { } form
            ? string.Format(texts.Culture, form, Number(texts, value))
            : Number(texts, value);

    // The id comes from the site, so only a plain one can name a text.
    private static string? Text(Texts texts, string prefix, string id, string suffix = "") =>
        id.Length > 0 && id.All(char.IsAsciiLetterOrDigit)
            && Enum.TryParse<TextKey>(prefix + char.ToUpperInvariant(id[0]) + id[1..] + suffix, out var key)
            ? texts[key]
            : null;
}
