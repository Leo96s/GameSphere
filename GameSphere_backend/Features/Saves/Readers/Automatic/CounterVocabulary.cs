using System.Text.RegularExpressions;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>How often a game counts something, which gives the scale of its achievements.</summary>
public enum CounterFrequency
{
    Rare,
    Normal,
    Frequent,
    VeryFrequent,
}

/// <summary>How clearly a name says the whole of a measure. The clearest one that a save has wins.</summary>
internal enum NameRank
{
    /// <summary>The name says that the value is of all time.</summary>
    Forever,

    /// <summary>Of all time, of the enemies only.</summary>
    ForeverOfEnemies,
    Normal,

    /// <summary>Of all time, in a form that is newer than the others.</summary>
    ForeverOfNewForm,

    /// <summary>A form of an older concept that is newer than the others, so it never voids what they give.</summary>
    NewForm,

    /// <summary>A part that stands for the whole only when the save has no total of it.</summary>
    OnlyWithoutTotal,
}

/// <summary>One number of a save as a measure. With <c>TakesLargest</c>, different values give the largest one.</summary>
internal readonly record struct Measurement(string Key, long Value, NameRank Rank, bool TakesLargest = false);

/// <summary>
/// The closed dictionary of the names that are read from a save. Every word of a name must be known, so that a limit,
/// a goal, a record or the counter of one session or person is never taken for a total. The level, the best marks and
/// the collections have their own measures, in <see cref="RecordVocabulary"/>.
/// The identifiers are translated by the interface, so they are never renamed.
/// </summary>
public static partial class CounterVocabulary
{
    /// <summary>The most save measures that a game without its own reader has.</summary>
    public const int MaxPerGame = 40;

    internal const string ChaptersKey = "auto:chapters";

    private const string Prefix = "auto:";
    internal const int MaxNameLength = 64;
    private const string Done = "completed finished cleared done";

    /// <summary>The order matters: it decides which measures enter first.</summary>
    private static readonly Concept[] All =
    [
        // Combat
        new("kills", CounterFrequency.Frequent, Alone: "kill kills killed defeated slain") { BaseKey = SaveMetricKeys.Mobs },
        new("shots", CounterFrequency.VeryFrequent, "shot shots bullet bullets arrow arrows", "fired shot", Alone: "shots"),
        new("hits", CounterFrequency.VeryFrequent, "shot shots hit hits attack attacks", "hit landed", Alone: "hits"),
        new("headshots", CounterFrequency.Frequent, "headshot headshots", "kill kills hit hits landed", Alone: "headshot headshots"),
        new("blocks", CounterFrequency.Frequent, "attack attacks hit hits", "blocked parried", Alone: "parry parries parried"),
        new("dodges", CounterFrequency.Frequent, "attack attacks", "dodged", Alone: "dodge dodges dodged"),
        new("damageDealt", CounterFrequency.VeryFrequent, "damage", "dealt done inflicted caused"),
        new("damageTaken", CounterFrequency.VeryFrequent, "damage", "taken received suffered"),
        new("assists", CounterFrequency.Normal, Alone: "assist assists assisted"),

        // The way through the game
        new("deaths", CounterFrequency.Normal, Alone: "death deaths died") { BaseKey = SaveMetricKeys.Deaths },
        new("jumps", CounterFrequency.VeryFrequent, Alone: "jump jumps jumped") { BaseKey = SaveMetricKeys.Jumps },
        new("falls", CounterFrequency.Normal, Alone: "fall falls fallen"),
        new("missions", CounterFrequency.Normal, "mission missions quest quests", Done),
        new("chapters", CounterFrequency.Rare, "chapter chapters", Done),
        new("levels", CounterFrequency.Rare, "level levels stage stages", Done),
        new("areas", CounterFrequency.Rare, "area areas zone zones region regions world worlds", Done),
        new("secrets", CounterFrequency.Rare, "secret secrets", "found discovered collected unlocked"),
        new("locations", CounterFrequency.Normal, "location locations place places landmark landmarks", "discovered found visited explored"),
        new("wins", CounterFrequency.Normal, "match matches game games battle battles fight fights race races", "won", Alone: "win wins won victory victories"),
        new("losses", CounterFrequency.Normal, "match matches game games battle battles fight fights race races", "lost", Alone: "loss losses defeats"),
        new("matches", CounterFrequency.Normal, "match matches game games round rounds battle battles", "played completed finished"),
        new("races", CounterFrequency.Normal, "race races", "played raced completed finished"),
        new("waves", CounterFrequency.Normal, "wave waves", "survived completed cleared"),
        new("puzzles", CounterFrequency.Normal, "puzzle puzzles", "solved completed"),

        // Collecting. Money and resources only count as what was accumulated: a balance goes up and down.
        new("items", CounterFrequency.Frequent, "item items object objects loot", "collected picked found looted gathered"),
        new("coins", CounterFrequency.VeryFrequent, "coin coins", "collected earned gained found made") { NewWords = ["made"] },
        new("coinsSpent", CounterFrequency.VeryFrequent, "coin coins", "spent"),
        new("gold", CounterFrequency.VeryFrequent, "gold", "collected earned gained found made") { NewWords = ["made"] },
        new("goldSpent", CounterFrequency.VeryFrequent, "gold", "spent"),
        new("money", CounterFrequency.VeryFrequent, "money cash credits", "collected earned gained found made") { NewWords = ["made"] },
        new("moneySpent", CounterFrequency.VeryFrequent, "money cash credits", "spent"),
        new("experience", CounterFrequency.VeryFrequent, "experience xp exp", "collected earned gained made") { NewWords = ["made"] },
        new("gems", CounterFrequency.Frequent, "gem gems", "collected earned gained found"),
        new("chests", CounterFrequency.Normal, "chest chests", "opened looted found"),
        new("keys", CounterFrequency.Normal, "key keys", "collected found"),
        new("cards", CounterFrequency.Normal, "card cards", "collected found obtained unlocked"),
        new("collectibles", CounterFrequency.Normal, "collectible collectibles treasure treasures", "collected found"),
        new("plants", CounterFrequency.Frequent, "plant plants herb herbs flower flowers", "collected picked gathered"),
        new("ores", CounterFrequency.Frequent, "ore ores", "collected mined gathered"),
        new("resources", CounterFrequency.VeryFrequent, "resource resources material materials", "collected gathered"),

        // Making
        new("crafted", CounterFrequency.Frequent, "item items object objects", "crafted crafts", Alone: "crafted crafts") { NewWords = ["crafts"] },
        new("built", CounterFrequency.Normal, "building buildings structure structures", "built constructed", Alone: "built"),
        new("upgrades", CounterFrequency.Normal, "upgrade upgrades", "bought purchased made unlocked") { Alone = "upgraded", MoreForms = "item+upgraded items+upgraded weapon+upgraded weapons+upgraded" },
        new("planted", CounterFrequency.Frequent, "crop crops seed seeds plant plants tree trees", "planted", Alone: "planted"),
        new("harvested", CounterFrequency.Frequent, "crop crops", "harvested", Alone: "harvested"),
        new("cooked", CounterFrequency.Normal, "meal meals dish dishes food foods", "cooked", Alone: "cooked"),
        new("fished", CounterFrequency.Normal, "fish fishes", "caught", Alone: "fished"),
        new("mined", CounterFrequency.VeryFrequent, "block blocks", "mined broken", Alone: "mined"),

        // People
        new("conversations", CounterFrequency.Normal, "people npc npcs", "talked", Alone: "conversation conversations"),
        new("trades", CounterFrequency.Normal, Alone: "trade trades traded"),
        new("friends", CounterFrequency.Rare, "friend friends", "made", Alone: "friends"),
        new("gifts", CounterFrequency.Normal, "gift gifts", "given sent"),
        new("sold", CounterFrequency.Frequent, "item items", "sold"),
        new("bought", CounterFrequency.Normal, "item items", "bought purchased"),
        new("tamed", CounterFrequency.Normal, "animal animals pet pets", "tamed", Alone: "tamed"),
        new("photos", CounterFrequency.Normal, "photo photos picture pictures", "taken"),

        // Distance, only with its unit in the name
        new("distance", CounterFrequency.Normal, "distance", "travelled traveled covered", Alone: "distance") { IsDistance = true },
        new("walked", CounterFrequency.Normal, "distance", "walked", Alone: "walked") { IsDistance = true },
        new("swum", CounterFrequency.Normal, "distance", "swum swam", Alone: "swum swam") { IsDistance = true },
        new("ridden", CounterFrequency.Normal, "distance", "ridden rode", Alone: "ridden rode") { IsDistance = true },
        new("driven", CounterFrequency.Normal, "distance", "driven drove", Alone: "driven drove") { IsDistance = true },
        new("flown", CounterFrequency.Normal, "distance", "flown flew", Alone: "flown flew") { IsDistance = true },

        // Newer concepts go at the end, so that those that already exist enter a set first.
        new("hands", CounterFrequency.Frequent, "hands", "played", Alone: "hands") { AloneNeedsCount = true },
        new("rebirths", CounterFrequency.Rare, "rebirth rebirths prestige prestiges ascension ascensions", "done completed",
            Alone: "rebirth rebirths prestige prestiges ascension ascensions") { MoreForms = "prestige+level" },
    ];

    /// <summary>The words that say which part of a concept is counted. "daily" is left out because it starts again.</summary>
    private static readonly (string Id, string Words)[] Kinds =
    [
        ("boss", "boss bosses"), ("elite", "elite elites"), ("enemy", "enemy enemies"), ("zombie", "zombie zombies"),
        ("monster", "monster monsters"), ("animal", "animal animals"), ("dragon", "dragon dragons"), ("robot", "robot robots"),
        ("alien", "alien aliens"), ("human", "human humans"),
        // "player" next to other words is neutral ("playerKills"), and only the plural says that players are counted.
        ("player", "players"),
        ("melee", "melee"), ("ranged", "ranged"), ("bow", "bow"), ("sword", "sword swords"), ("gun", "gun guns"),
        ("magic", "magic magical"), ("stealth", "stealth"), ("critical", "critical"), ("perfect", "perfect"), ("rare", "rare"),
        ("legendary", "legendary"), ("epic", "epic"), ("secret", "secret secrets"), ("side", "side"), ("main", "main"),
    ];

    /// <summary>Kinds that happen less often, so their scale is the one below that of the concept.</summary>
    private static readonly string[] ScarceKinds = ["boss", "dragon", "legendary", "epic"];

    /// <summary>
    /// A level with one of these words holds limits, goals, periods, settings, prices or the counters of other people,
    /// never totals. As the counter itself they are read as any other word.
    /// </summary>
    private static readonly HashSet<string> Refusing =
    [
        .. ("max maximum min minimum limit limits cap goal goals target targets required requirement requirements objective objectives "
            + "session daily weekly monthly today current run runs last best highest record records average cached "
            + "setting settings config options control controls binding bindings keybindings input keyboard "
            + "price prices cost costs reward rewards "
            + "friend friends party team teams teammate teammates ally allies guild clan squad "
            + "leaderboard leaderboards ranking rankings scoreboard highscore highscores rival rivals opponent opponents").Split(' '),
    ];

    /// <summary>The names that the reader of JSON counters accepted, also joined or in capitals.</summary>
    private static readonly Dictionary<string, string> OldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["deaths"] = SaveMetricKeys.Deaths, ["deathCount"] = SaveMetricKeys.Deaths, ["totalDeaths"] = SaveMetricKeys.Deaths,
        ["kills"] = SaveMetricKeys.Mobs, ["killCount"] = SaveMetricKeys.Mobs, ["totalKills"] = SaveMetricKeys.Mobs,
        ["jumps"] = SaveMetricKeys.Jumps, ["jumpCount"] = SaveMetricKeys.Jumps, ["totalJumps"] = SaveMetricKeys.Jumps,
    };

    /// <summary>A word that says that something was counted.</summary>
    private static readonly HashSet<string> Counting = [.. "total count num number amount times".Split(' ')];

    /// <summary>Alone, each of these can be an action of the controls and not a count.</summary>
    private static readonly HashSet<string> Singular =
        [.. "kill death jump fall headshot win victory loss dodge parry trade assist conversation rebirth prestige ascension".Split(' ')];

    /// <summary>The kinds that can be who killed, so that their defeats could be of either side.</summary>
    private static readonly HashSet<string> Creatures =
        [.. "boss elite enemy zombie monster animal dragon robot alien human player".Split(' ')];

    private static readonly HashSet<string> Neutral = [.. "total count num number amount of times stat stats player lifetime ever alltime overall m n".Split(' ')];

    /// <summary>Kilometres in each unit.</summary>
    private static readonly Dictionary<string, double> Units = new()
    {
        ["meter"] = 0.001, ["meters"] = 0.001, ["metre"] = 0.001, ["metres"] = 0.001,
        ["km"] = 1, ["kilometer"] = 1, ["kilometers"] = 1, ["kilometre"] = 1, ["kilometres"] = 1,
        ["mile"] = 1.609344, ["miles"] = 1.609344, ["cm"] = 0.00001,
    };

    private static readonly Dictionary<string, string> Joined = new()
    {
        ["head shot"] = "headshot", ["head shots"] = "headshots", ["picked up"] = "picked", ["all time"] = "alltime",
    };

    private static readonly Dictionary<string, Concept> Forms = All.SelectMany(concept => concept.Forms.Select(form => (form, concept)))
        .ToDictionary(pair => pair.form, pair => pair.concept);

    private static readonly Dictionary<string, string> KindWords = Kinds
        .SelectMany(kind => kind.Words.Split(' ').Select(word => (word, kind.Id))).ToDictionary(pair => pair.word, pair => pair.Id);

    public static readonly IReadOnlyList<string> Concepts = All.Select(concept => concept.Id).ToList();

    public static readonly IReadOnlyList<string> Qualifiers = Kinds.Select(kind => kind.Id).ToList();

    private static readonly (string Key, CounterFrequency Frequency)[] Measured = All.SelectMany(concept =>
        Qualifiers.Where(kind => !IsSameAsWhole(concept, kind))
            .Select(kind => ($"{Prefix}{concept.Id}:{kind}", ScarceKinds.Contains(kind) ? Scarcer(concept.Frequency) : concept.Frequency))
            .Prepend((concept.Key, concept.Frequency))).ToArray();

    /// <summary>Every key that the reader can give, in the order of the dictionary.</summary>
    public static readonly IReadOnlyList<string> Keys =
    [
        SaveMetricKeys.Completion, RecordVocabulary.LevelKey, .. RecordVocabulary.MarkKeys,
        .. Measured.Select(measure => measure.Key), .. StoryVocabulary.Keys, .. RecordVocabulary.CollectionKeys,
    ];

    private static readonly Dictionary<string, int> Order = Keys.Select((key, index) => (key, index)).ToDictionary(pair => pair.key, pair => pair.index);

    /// <summary>The keys that are only of this dictionary, with their frequency. The others already have their scale.</summary>
    public static IEnumerable<(string Key, CounterFrequency Frequency)> NewScales =>
        Measured.Where(measure => measure.Key.StartsWith(Prefix, StringComparison.Ordinal));

    public static int OrderOf(string key) => Order.GetValueOrDefault(key, int.MaxValue);

    /// <summary>Whether a level with this name refuses every counter under it.</summary>
    internal static bool Refuses(string name)
    {
        var previous = string.Empty;
        foreach (var match in CamelCase().EnumerateMatches(name))
        {
            var word = name.Substring(match.Index, match.Length).ToLowerInvariant();
            // Also two words together, as in "highScores" or "scoreBoard".
            if (Refusing.Contains(word) || Refusing.Contains(previous + word))
            {
                return true;
            }

            previous = word;
        }

        return false;
    }

    /// <summary>
    /// The measure that a number stands for, or null when its name is not clearly one. When the name only says the
    /// kind, such as "boss", the name of the level above completes it.
    /// </summary>
    internal static Measurement? Measure(NamedNumber number)
    {
        var (parent, name, value, atTop, isList, _, _) = number;
        // Before anything else looks at it: many numbers can share one very long name.
        if (name.Length > MaxNameLength)
        {
            return null;
        }

        if (isList)
        {
            return Collection(name) is { } set ? set with { Value = (long)value } : null;
        }

        if (RecordVocabulary.IsLevelName(name))
        {
            return atTop && value is >= 1 and <= RecordVocabulary.MaxLevel && value == Math.Floor(value)
                ? new Measurement(RecordVocabulary.LevelKey, (long)value, NameRank.Normal)
                : null;
        }

        if (OldNames.TryGetValue(name.Replace("_", string.Empty), out var old))
        {
            return new Measurement(old, (long)value, NameRank.Normal);
        }

        if (Words(name) is not { } words)
        {
            return null;
        }

        if (RecordVocabulary.Mark(words.Where(word => !Neutral.Contains(word)).ToList()) is { } mark)
        {
            return new Measurement(mark, (long)value, RankOf(words), TakesLargest: true);
        }

        if (words is [var only] && (only == "player" || KindWords.ContainsKey(only)) && !Forms.ContainsKey(only))
        {
            if (parent is null || Words(parent) is not { } above)
            {
                return null;
            }

            words = [.. above, only == "player" ? "players" : only];
        }

        // With the words of the level above, when it completes the name.
        var rank = RankOf(words);
        // "timesKilled" or "playerKilled" can be how often the player died, and "enemyDefeats" who won.
        if ((words.Any(word => word is "times" or "player") && words.Any(word => word is "killed" or "defeated" or "slain"))
            || (words.Contains("defeats") && words.Any(word => KindWords.TryGetValue(word, out var creature) && Creatures.Contains(creature))))
        {
            return null;
        }

        var counted = words.Any(Counting.Contains);
        words.RemoveAll(Neutral.Contains);
        var units = words.Where(Units.ContainsKey).ToList();
        words.RemoveAll(Units.ContainsKey);
        if (units.Count == 0 && IsCompletion(words))
        {
            // Between 0 and 1 it could be a fraction or less than one percent.
            return value is > 1 and <= 100 ? new Measurement(SaveMetricKeys.Completion, (long)value, rank) : null;
        }

        if (Match(words) is not var (concept, kind) || units.Count != (concept.IsDistance ? 1 : 0)
            || (kind is null && !counted && words is [var single] && Singular.Contains(single))
            || (concept.AloneNeedsCount && !counted && !words.Contains("played")))
        {
            return null;
        }

        var sameAsWhole = kind is not null && IsSameAsWhole(concept, kind);
        var key = kind is null || sameAsWhole ? concept.Key : $"{Prefix}{concept.Id}:{kind}";
        if (words.Any(concept.NewWords.Contains))
        {
            rank = rank == NameRank.Forever ? NameRank.ForeverOfNewForm : NameRank.NewForm;
        }
        else if (sameAsWhole)
        {
            rank = rank == NameRank.Forever ? NameRank.ForeverOfEnemies : NameRank.OnlyWithoutTotal;
        }

        return new Measurement(key, (long)(concept.IsDistance ? value * Units[units[0]] : value), rank);
    }

    /// <summary>The measure of a collection with this name, still without how many entries it has.</summary>
    internal static Measurement? Collection(string name) =>
        Words(name) is { } words && RecordVocabulary.Collection(words.Where(word => !Neutral.Contains(word)).ToList()) is { } key
            ? new Measurement(key, 0, RankOfCollection(words))
            : null;

    /// <summary>"seen" and "read" are newer than the other actions, so they never void what "found" gives.</summary>
    private static NameRank RankOfCollection(List<string> words) =>
        !words.Any(RecordVocabulary.IsNewAction) ? RankOf(words)
        : RankOf(words) == NameRank.Forever ? NameRank.ForeverOfNewForm : NameRank.NewForm;

    private static NameRank RankOf(List<string> words) =>
        words.Any(word => word is "ever" or "alltime" or "lifetime") ? NameRank.Forever : NameRank.Normal;

    /// <summary>The enemies are who is killed, so games do not tell "enemies killed" from "kills".</summary>
    private static bool IsSameAsWhole(Concept concept, string kind) => concept.BaseKey == SaveMetricKeys.Mobs && kind == "enemy";

    private static bool IsCompletion(List<string> words) =>
        words.Count == 2
        && words.Any(word => word is "completion" or "complete" or "completed")
        && words.Any(word => word is "percentage" or "percent" or "pct");

    /// <summary>The words as they are, or else without one of them that says the kind.</summary>
    private static (Concept Concept, string? Kind)? Match(List<string> words)
    {
        if (words.Count is 0 or > 3)
        {
            return null;
        }

        if (Find(words) is { } whole)
        {
            return (whole, null);
        }

        for (var index = 0; index < words.Count; index++)
        {
            if (KindWords.TryGetValue(words[index], out var kind)
                && Find(words.Where((_, other) => other != index).ToList()) is { } concept)
            {
                return (concept, kind);
            }
        }

        return null;
    }

    private static Concept? Find(List<string> words) => Forms.GetValueOrDefault(string.Join(' ', words.Order(StringComparer.Ordinal)));

    /// <returns>The words in lower case, or null when the name has something that is not a word.</returns>
    private static List<string>? Words(string name)
    {
        if (name.Length > MaxNameLength)
        {
            return null;
        }

        var words = new List<string>();
        foreach (var part in name.Split(['_', '-', '.', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.All(char.IsAsciiLetter))
            {
                return null;
            }

            words.AddRange(CamelCase().Matches(part).Select(match => match.Value.ToLowerInvariant()));
        }

        for (var index = words.Count - 2; index >= 0; index--)
        {
            if (Joined.TryGetValue($"{words[index]} {words[index + 1]}", out var word))
            {
                words[index] = word;
                words.RemoveAt(index + 1);
            }
        }

        return words.Count == 0 ? null : words;
    }

    private static CounterFrequency Scarcer(CounterFrequency frequency) =>
        frequency == CounterFrequency.Rare ? frequency : frequency - 1;

    // "NPCsTalked" is npcs and talked, "XPEarned" is xp and earned.
    [GeneratedRegex("[A-Z]{2,}s(?![a-z])|[A-Z]+(?![a-z])|[A-Z]?[a-z]+")]
    private static partial Regex CamelCase();

    /// <summary>
    /// A concept is named by one of the words that stand alone, or by one of its objects together with one of its
    /// actions, in any order.
    /// </summary>
    private sealed record Concept(string Id, CounterFrequency Frequency, string Objects = "", string Actions = "", string Alone = "")
    {
        public string? BaseKey { get; init; }

        public bool IsDistance { get; init; }

        /// <summary>Alone, the word only counts with a word that says that something was counted.</summary>
        public bool AloneNeedsCount { get; init; }

        /// <summary>The words that were added to a concept that already existed.</summary>
        public string[] NewWords { get; init; } = [];

        /// <summary>Pairs that the objects and actions cannot say, as "item+upgraded".</summary>
        public string MoreForms { get; init; } = "";

        /// <summary>The key without a kind. Kills, deaths and jumps keep the key and the scale they already had.</summary>
        public string Key => BaseKey ?? Prefix + Id;

        public IEnumerable<string> Forms => Split(Alone)
            .Concat(Split(Objects).SelectMany(_ => Split(Actions), (first, second) => Form(first, second)))
            .Concat(Split(MoreForms).Select(pair => pair.Split('+')).Select(pair => Form(pair[0], pair[1])))
            .Distinct();

        private static string Form(string first, string second) =>
            string.Join(' ', new[] { first, second }.Order(StringComparer.Ordinal));

        private static string[] Split(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
