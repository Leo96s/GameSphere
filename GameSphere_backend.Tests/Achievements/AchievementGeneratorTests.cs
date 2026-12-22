#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Tests.Saves;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class AchievementGeneratorTests
{
    private static readonly SaveReaderCatalog Catalog = new([new DaveTheDiverReader(), new MinecraftStatsReader(), new AutomaticReader()]);

    private static IEnumerable<string> AllMetrics => typeof(SaveMetricKeys)
        .GetFields(BindingFlags.Public | BindingFlags.Static).Select(constant => (string)constant.GetRawConstantValue()!);

    [Fact]
    public void Games_with_more_information_get_more_achievements()
    {
        var minecraft = Generate(Catalog.Read(SaveSamples.Minecraft)!.Metrics.Keys);
        var dave = Generate(Catalog.Read(SaveSamples.DaveTheDiver)!.Metrics.Keys);
        var simple = Generate([SaveMetricKeys.Deaths]);

        Assert.True(minecraft.Count > dave.Count, $"{minecraft.Count} and {dave.Count}");
        Assert.True(dave.Count > 50, $"{dave.Count}");
        Assert.InRange(simple.Count, 4, 12);
    }

    [Fact]
    public void Every_metric_has_achievements_from_easy_to_epic_with_growing_targets()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            foreach (var group in AchievementGenerator.Generate("game", AllMetrics, new Random(seed)).GroupBy(achievement => achievement.Metric))
            {
                var tiers = group.OrderBy(achievement => achievement.Tier).ToList();
                Assert.Equal(Enumerable.Range(1, tiers.Count), tiers.Select(tier => tier.Tier));
                Assert.All(tiers.Zip(tiers.Skip(1)), pair =>
                {
                    Assert.True(pair.First.Target < pair.Second.Target, $"{group.Key}: {pair.First.Target}, {pair.Second.Target}");
                    Assert.True(pair.First.Difficulty <= pair.Second.Difficulty, group.Key);
                });
                Assert.True(tiers[0].Target > 0);
            }
        }

        Assert.Equal(AllMetrics.Order(), Generate(AllMetrics).Select(achievement => achievement.Metric).Distinct().Order());
    }

    [Fact]
    public void Draws_are_random_but_never_ask_for_more_than_the_game_has()
    {
        var draws = Enumerable.Range(0, 200).Select(seed => AchievementGenerator.Generate("dave-the-diver", [SaveMetricKeys.Photos, SaveMetricKeys.Fish], new Random(seed))).ToList();

        Assert.True(draws.Select(draw => string.Join(',', draw.Select(achievement => achievement.Target))).Distinct().Count() > 20);
        Assert.All(draws.SelectMany(draw => draw).Where(achievement => achievement.Metric == SaveMetricKeys.Photos), achievement => Assert.True(achievement.Target <= 16));
    }

    [Fact]
    public void Completion_has_the_same_ten_targets_for_everybody()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var set = AchievementGenerator.Generate("game", [SaveMetricKeys.Completion], new Random(seed));

            Assert.Equal([10, 20, 30, 40, 50, 60, 70, 80, 90, 100], set.Select(achievement => achievement.Target));
            Assert.Equal(
                [.. Enumerable.Repeat(AchievementDifficulty.Easy, 3), .. Enumerable.Repeat(AchievementDifficulty.Medium, 3),
                    .. Enumerable.Repeat(AchievementDifficulty.Hard, 3), AchievementDifficulty.Epic],
                set.Select(achievement => achievement.Difficulty));
        }
    }

    [Fact]
    public void Fixed_targets_do_not_change_the_draw_of_the_other_metrics()
    {
        var alone = AchievementGenerator.Generate("game", [SaveMetricKeys.Deaths], new Random(7));
        var after = AchievementGenerator.Generate("game", [SaveMetricKeys.Completion, SaveMetricKeys.Deaths], new Random(7));

        Assert.Equal(alone.Select(achievement => achievement.Target),
            after.Where(achievement => achievement.Metric == SaveMetricKeys.Deaths).Select(achievement => achievement.Target));
    }

    [Fact]
    public void Unknown_metric_gives_nothing()
    {
        Assert.Empty(Generate(["unknown"]));
    }

    [Theory]
    [InlineData(0, 1, 0, 200)]
    [InlineData(199, 1, 199, 200)]
    [InlineData(200, 2, 0, 250)]
    [InlineData(449, 2, 249, 250)]
    [InlineData(450, 3, 0, 300)]
    [InlineData(750, 4, 0, 350)]
    public void Level_follows_the_approved_curve(long xp, int level, long xpInLevel, long xpForNextLevel)
    {
        Assert.Equal(new PlayerLevel(level, xpInLevel, xpForNextLevel), PlayerLevel.From(xp));
    }

    [Fact]
    public void Each_difficulty_has_the_approved_xp()
    {
        Assert.Equal([50, 100, 250, 600, 1200, 2500, 5000], Enum.GetValues<AchievementDifficulty>().Order().Select(AchievementXp.Of));
    }

    private static IReadOnlyList<GameAchievement> Generate(IEnumerable<string> metrics) => AchievementGenerator.Generate("game", metrics, new Random(1));
}
