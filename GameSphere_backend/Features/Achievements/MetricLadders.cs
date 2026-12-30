using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;

namespace GameSphere_backend.Features.Achievements;

/// <summary>The highest targets that can be drawn for one metric, by difficulty.</summary>
/// <remarks>Only counters without a known maximum have unique targets, and legendary ones are for them, levels and marks.</remarks>
public sealed record MetricLadder(long[] Easy, long[] Medium, long[] Hard, long[] Epic, long[]? Legendary = null, long[]? Unique = null)
{
    public IEnumerable<(AchievementDifficulty Difficulty, long Target)> Steps =>
        Easy.Select(target => (AchievementDifficulty.Easy, target))
            .Concat(Medium.Select(target => (AchievementDifficulty.Medium, target)))
            .Concat(Hard.Select(target => (AchievementDifficulty.Hard, target)))
            .Concat(Epic.Select(target => (AchievementDifficulty.Epic, target)))
            .Concat((Legendary ?? []).Select(target => (AchievementDifficulty.Legendary, target)))
            .Concat((Unique ?? []).Select(target => (AchievementDifficulty.Unique, target)));

    /// <summary>The targets are used as written, without a draw.</summary>
    public bool FixedTargets { get; init; }
}

/// <summary>
/// The scale of each metric. The targets never come from the save of a user, so an edited save
/// cannot make the achievements of everybody impossible. Where a game has a limited amount of
/// something, such as photo spots, the last target is an amount that is known to exist.
/// New steps go at the end, because stored sets get them by their position.
/// </summary>
public static class MetricLadders
{
    public static readonly IReadOnlyDictionary<string, MetricLadder> All = WithAutomaticScales(new()
    {
        // Dave the Diver
        [SaveMetricKeys.Fish] = new([10, 50, 120], [250, 500, 800], [1500, 2500], [5000], [10_000], [25_000]),
        [SaveMetricKeys.Species] = new([10, 30], [60, 90], [120, 140], [160]),
        [SaveMetricKeys.Depth] = new([50, 100, 150], [220, 300], [400, 540], [700]),
        [SaveMetricKeys.Haul] = new([10, 18], [26, 35], [45, 55], [65]),
        [SaveMetricKeys.Missions] = new([5, 15, 30], [55, 80, 110], [140, 170], [200]),
        [SaveMetricKeys.Recipes] = new([3, 8], [13, 18], [22], [26]),
        [SaveMetricKeys.RecipeUpgrades] = new([10, 25], [45, 65], [85], [105]),
        [SaveMetricKeys.Photos] = new([2, 4], [7, 10], [13], [16]),
        [SaveMetricKeys.Harpoon] = new([20, 60], [120, 200], [350, 600], [1000], [2500], [5000]),
        [SaveMetricKeys.WeaponHunts] = new([10, 40, 80], [150, 300], [500, 800], [1500], [3000], [6000]),
        [SaveMetricKeys.Melee] = new([3, 10], [20, 35], [60, 100], [200], [500], [1000]),
        [SaveMetricKeys.Weapons] = new([1, 3], [5], [6], [7]),
        [SaveMetricKeys.Collected] = new([50, 150, 400], [800, 1500], [2500, 4000], [8000], [16_000], [40_000]),

        // Minecraft
        [SaveMetricKeys.Mined] = new([100, 1000, 3000], [8000, 15_000, 25_000], [50_000, 100_000], [250_000, 500_000], [1_000_000], [2_500_000]),
        [SaveMetricKeys.BlockKinds] = new([10, 25, 45], [70, 100], [140, 180], [230]),
        [SaveMetricKeys.Diamonds] = new([1, 5, 15], [30, 64], [128, 256], [640], [1500], [4000]),
        [SaveMetricKeys.Debris] = new([1, 4], [8, 16], [32, 64], [144], [300], [700]),
        [SaveMetricKeys.Crafted] = new([50, 250, 700], [1500, 4000, 8000], [15_000, 30_000], [75_000], [150_000], [400_000]),
        [SaveMetricKeys.CraftedKinds] = new([10, 25, 45], [70, 100], [150, 200], [280]),
        [SaveMetricKeys.PickedUp] = new([200, 1000, 4000], [10_000, 25_000], [50_000, 100_000], [300_000], [750_000], [2_000_000]),
        [SaveMetricKeys.ToolsBroken] = new([1, 5, 12], [25, 50], [100, 175], [300], [700], [1500]),
        [SaveMetricKeys.Walked] = new([2, 10, 30], [60, 120, 200], [400, 750], [1500], [4000], [10_000]),
        [SaveMetricKeys.Swum] = new([1, 3], [8, 15], [30, 60], [120], [300], [750]),
        [SaveMetricKeys.Sailed] = new([1, 5], [15, 35], [70, 140], [300], [750], [2000]),
        [SaveMetricKeys.Ridden] = new([1, 5], [15, 35], [70, 140], [300], [750], [2000]),
        [SaveMetricKeys.Glided] = new([1, 10], [40, 100], [250, 500], [1500], [4000], [10_000]),
        [SaveMetricKeys.Climbed] = new([50, 200], [500, 1200], [2500, 5000], [8849], [20_000], [50_000]),
        [SaveMetricKeys.Mobs] = new([10, 50, 120], [250, 500, 1000], [2000, 5000], [15_000], [40_000], [100_000]),
        [SaveMetricKeys.MobKinds] = new([3, 8, 14], [20, 28], [36, 44], [55]),
        [SaveMetricKeys.Dragons] = new([], [1], [3], [10], [25], [50]),
        [SaveMetricKeys.Withers] = new([], [1], [3, 6], [15], [30], [75]),
        [SaveMetricKeys.Raids] = new([], [1, 3], [8], [20], [50], [100]),
        [SaveMetricKeys.Damage] = new([100, 500, 1500], [4000, 10_000], [25_000, 60_000], [150_000], [400_000], [1_000_000]),
        [SaveMetricKeys.Jumps] = new([100, 1000, 3000], [8000, 20_000], [50_000, 100_000], [250_000], [600_000], [1_500_000]),
        [SaveMetricKeys.Deaths] = new([1, 5, 12], [25, 50], [100, 175], [300], [700], [1500]),
        [SaveMetricKeys.Sleeps] = new([1, 10, 30], [60, 100], [200, 365], [1000], [2000], [4000]),
        [SaveMetricKeys.Trades] = new([1, 10, 30], [80, 200], [500, 1000], [3000], [7500], [20_000]),
        [SaveMetricKeys.Bred] = new([2, 10, 30], [75, 150], [300, 600], [1500], [4000], [10_000]),
        [SaveMetricKeys.Fished] = new([1, 10, 30], [75, 150], [300, 600], [1500], [4000], [10_000]),
        [SaveMetricKeys.Chests] = new([10, 50, 150], [400, 1000], [2500, 5000], [12_000], [25_000], [60_000]),
        [SaveMetricKeys.Enchanted] = new([1, 5, 12], [25, 50], [100, 200], [400], [1000], [2500]),
        [SaveMetricKeys.PlayTime] = new([1, 5, 15], [30, 60, 100], [200, 350], [500, 1000], [2000], [5000]),

        // Red Dead Redemption 2
        [SaveMetricKeys.Completion] = new([10, 20, 30], [40, 50, 60], [70, 80, 90], [100]) { FixedTargets = true },
        [SaveMetricKeys.Rdr2Kills] = new([10, 50, 150], [300, 600], [1000, 1500], [2500], [5000], [10_000]),
        [SaveMetricKeys.Rdr2Headshots] = new([5, 25, 75], [150, 300], [500, 800], [1500], [3000], [6000]),
        [SaveMetricKeys.Rdr2Hits] = new([25, 100, 300], [600, 1200], [2000, 3000], [5000], [10_000], [20_000]),
        [SaveMetricKeys.Rdr2Disarms] = new([1, 5, 10], [20, 35], [50, 75], [120], [250], [500]),
        [SaveMetricKeys.Rdr2Hatshots] = new([1, 10, 25], [50, 80], [120, 170], [250], [500], [1000]),
        [SaveMetricKeys.Rdr2Executions] = new([1, 3], [6, 10], [15, 25], [50], [100], [200]),
        [SaveMetricKeys.Rdr2MeleeHits] = new([10, 50, 120], [250, 400], [600, 900], [1500], [3000], [6000]),
        [SaveMetricKeys.Rdr2Counters] = new([1, 5], [10, 20], [30, 50], [80], [160], [300]),
        [SaveMetricKeys.Rdr2Throws] = new([1, 10, 25], [50, 75], [100, 150], [250], [500], [1000]),
        [SaveMetricKeys.Rdr2FurthestKill] = new([20, 40], [60, 80], [100, 130], [160], [200], [300]),
        [SaveMetricKeys.Rdr2DeadEye] = new([10, 50, 150], [300, 600], [1000, 2000], [3500], [7000], [15_000]),
        [SaveMetricKeys.Rdr2Lassoed] = new([1, 3], [7, 12], [20, 30], [50], [100], [200]),
        [SaveMetricKeys.Rdr2Hogtied] = new([1, 3], [7, 12], [20, 30], [50], [100], [200]),
        [SaveMetricKeys.Rdr2Skinned] = new([1, 10, 30], [75, 150], [300, 600], [1000], [2000], [5000]),
        [SaveMetricKeys.Rdr2Tracked] = new([1, 10, 25], [50, 100], [200, 350], [600], [1200], [2500]),
        [SaveMetricKeys.Rdr2Fish] = new([1, 5, 10], [20, 35], [50, 80], [120], [250], [500]),
        [SaveMetricKeys.Rdr2FishWeight] = new([5, 20], [50, 100], [250, 500], [1000], [2000], [4000]),
        [SaveMetricKeys.Rdr2Plants] = new([1, 10, 25], [50, 100], [175, 250], [400], [800], [1600]),
        [SaveMetricKeys.Rdr2Crafted] = new([1, 10, 20], [35, 60], [100, 175], [300], [600], [1200]),
        [SaveMetricKeys.Rdr2Provisions] = new([5, 20, 50], [100, 175], [275, 400], [600], [1200], [2500]),
        [SaveMetricKeys.Rdr2Medicine] = new([5, 20, 50], [80, 140], [220, 320], [500], [1000], [2000]),
        [SaveMetricKeys.Rdr2Ridden] = new([5, 25, 75], [150, 300], [450, 600], [900], [1800], [4000]),
        [SaveMetricKeys.Rdr2Walked] = new([2, 10, 25], [50, 90], [140, 200], [350], [700], [1500]),
        [SaveMetricKeys.Rdr2Looted] = new([5, 25, 75], [150, 300], [450, 650], [1000], [2000], [4000]),
        [SaveMetricKeys.Rdr2Ambushes] = new([1, 3], [6, 10], [15, 20], [35], [70], [150]),
        [SaveMetricKeys.Rdr2UniqueEncounters] = new([5, 15], [30, 45], [60, 75], [90]),
        [SaveMetricKeys.Rdr2Freefalls] = new([1, 5, 15], [25, 45], [70, 100], [150], [300], [600]),
        [SaveMetricKeys.Rdr2Shacks] = new([1, 3], [5, 8], [12], [15]),
    });

    /// <summary>The metrics of the automatic reader, whose totals have a scale by how often a game counts them.</summary>
    private static Dictionary<string, MetricLadder> WithAutomaticScales(Dictionary<string, MetricLadder> ladders)
    {
        var scales = new Dictionary<CounterFrequency, MetricLadder>
        {
            [CounterFrequency.Rare] = new([1, 3], [5, 10], [20, 35], [60], [120], [250]),
            [CounterFrequency.Normal] = new([5, 20, 50], [100, 200], [400, 700], [1200], [2500], [5000]),
            [CounterFrequency.Frequent] = new([25, 100, 300], [750, 1500], [3000, 6000], [12_000], [30_000], [75_000]),
            [CounterFrequency.VeryFrequent] = new([100, 1000, 3000], [8000, 20_000], [50_000, 100_000], [250_000], [600_000], [1_500_000]),
        };
        foreach (var (key, frequency) in CounterVocabulary.NewScales)
        {
            ladders.Add(key, scales[frequency]);
        }

        // A level, the best marks and the collections have fixed targets, and most have a known end.
        var level = new MetricLadder([5, 10, 15], [20, 30], [40, 50], [75], [100]) { FixedTargets = true };
        ladders.Add(RecordVocabulary.LevelKey, level);
        foreach (var key in RecordVocabulary.MarkKeys)
        {
            ladders.Add(key, key switch
            {
                "auto:best:combo" => new([10, 25, 50], [75, 100], [150, 200], [300], [500]) { FixedTargets = true },
                "auto:best:score" => new([100, 1000, 10_000], [50_000, 100_000], [500_000, 1_000_000], [10_000_000], [100_000_000], [1_000_000_000])
                {
                    FixedTargets = true,
                },
                _ => level,
            });
        }

        var collection = new MetricLadder([1, 3, 5], [10, 15], [25, 40], []) { FixedTargets = true };
        foreach (var key in RecordVocabulary.CollectionKeys)
        {
            ladders.Add(key, collection);
        }

        // Things found or done, one by one.
        var marks = new MetricLadder([2, 5, 10], [15, 25], [40, 60], [100]) { FixedTargets = true };
        foreach (var key in StoryVocabulary.Keys)
        {
            ladders.Add(key, marks);
        }

        return ladders;
    }
}
