namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// The part of the dictionary for what is not a total: the level, the best marks and the collections. None of these
/// ever counts for a total.
/// </summary>
internal static class RecordVocabulary
{
    public const string LevelKey = "auto:level";
    public const int MaxLevel = 1000;
    private const string BestPrefix = "auto:best:";
    private const string SetPrefix = "auto:set:";

    private static readonly HashSet<string> LevelNames =
        new("level playerLevel characterLevel heroLevel accountLevel".Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>The levels above a player level that only group the data of the save.</summary>
    private static readonly HashSet<string> Containers =
        new("value data gameData save saveData player playerData character hero profile stats".Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>The order matters, as in the rest of the dictionary.</summary>
    private static readonly (string Id, string Words)[] Marks =
    [
        ("wave", "wave waves"), ("round", "round rounds blind blinds"), ("floor", "floor floors"), ("stage", "stage stages"),
        ("level", "level levels"), ("score", "score scores"), ("combo", "combo combos streak streaks"),
    ];

    private static readonly (string Id, string Words)[] Collections =
    [
        ("weapons", "weapon weapons"), ("items", "item items loot"), ("skins", "skin skins outfit outfits hat hats cosmetic cosmetics"),
        ("characters", "character characters hero heroes"), ("levels", "level levels stage stages map maps"),
        ("areas", "area areas zone zones region regions world worlds"), ("locations", "location locations place places"),
        ("recipes", "recipe recipes"), ("abilities", "ability abilities skill skills perk perks power powers spell spells"),
        ("upgrades", "upgrade upgrades"), ("cards", "card cards"),
        ("collectibles", "collectible collectibles treasure treasures relic relics wing wings"), ("trophies", "trophy trophies medal medals"),
        ("secrets", "secret secrets"), ("vehicles", "vehicle vehicles car cars ship ships boat boats"),
        ("creatures", "creature creatures monster monsters pet pets"), ("documents", "document documents book books note notes"), ("people", "npcs npc people"),
    ];

    private static readonly HashSet<string> MarkActions = [.. "reached cleared beaten survived completed".Split(' ')];

    private static readonly HashSet<string> CollectionActions =
        [.. "unlocked discovered collected visited explored found completed cleared".Split(' ')];

    /// <summary>The only actions of people, who are not unlocked or collected.</summary>
    private static readonly HashSet<string> PeopleActions = [.. "visited met found discovered".Split(' ')];

    /// <summary>Only documents: of anything else, these are usually notices that the menu has already shown.</summary>
    private static readonly HashSet<string> SeenDocuments = [.. "seen read".Split(' ')];

    private static readonly HashSet<string> AnyAction = [.. CollectionActions, .. PeopleActions, .. SeenDocuments];

    private static readonly Dictionary<string, string> MarkWords = ByWord(Marks);

    private static readonly Dictionary<string, string> CollectionWords = ByWord(Collections);

    public static readonly IReadOnlyList<string> MarkKeys = Marks.Select(mark => BestPrefix + mark.Id).ToList();

    public static readonly IReadOnlyList<string> CollectionKeys = Collections.Select(collection => SetPrefix + collection.Id).ToList();

    public static bool IsLevelName(string name) => LevelNames.Contains(name.Replace("_", string.Empty));

    public static bool IsContainer(string name) =>
        name.Length <= CounterVocabulary.MaxNameLength && Containers.Contains(name.Replace("_", string.Empty));

    /// <param name="words">The words of the name without the neutral ones.</param>
    /// <returns>
    /// The key of a best mark: "highest" or "best" with the thing, or "max" with the thing and what was done with it,
    /// since "maxWave" alone is a limit.
    /// </returns>
    public static string? Mark(IReadOnlyList<string> words)
    {
        var rest = words.ToList();
        var best = rest.RemoveAll(word => word is "highest" or "best");
        var max = rest.RemoveAll(word => word == "max");
        var actions = rest.RemoveAll(MarkActions.Contains);
        var isMark = (best == 1 && max == 0 && actions <= 1) || (best == 0 && max == 1 && actions == 1);
        return isMark && rest is [var thing] && MarkWords.TryGetValue(thing, out var id) ? BestPrefix + id : null;
    }

    /// <summary>Whether this is an action that was added to a collection that already existed.</summary>
    public static bool IsNewAction(string word) => SeenDocuments.Contains(word);

    /// <param name="words">The words of the name of a list without the neutral ones.</param>
    /// <returns>The key of a collection: one action and one thing.</returns>
    public static string? Collection(IReadOnlyList<string> words)
    {
        var rest = words.ToList();
        var actions = rest.Where(AnyAction.Contains).ToList();
        rest.RemoveAll(AnyAction.Contains);
        if (actions is not [var action] || rest is not [var thing] || !CollectionWords.TryGetValue(thing, out var id))
        {
            return null;
        }

        var allowed = id == "people"
            ? PeopleActions.Contains(action)
            : CollectionActions.Contains(action) || (id == "documents" && SeenDocuments.Contains(action));
        return allowed ? SetPrefix + id : null;
    }

    private static Dictionary<string, string> ByWord((string Id, string Words)[] things) => things
        .SelectMany(thing => thing.Words.Split(' ').Select(word => (word, thing.Id))).ToDictionary(pair => pair.word, pair => pair.Id);
}
