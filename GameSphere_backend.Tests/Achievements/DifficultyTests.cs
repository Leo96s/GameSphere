#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Medals;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class DifficultyTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private static int _lastAppId = 8_000_000;

    private readonly CommandLog _commands = new();

    public DifficultyTests(PostgreSqlFixture database) : base(database)
    {
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(logging => logging
            .AddProvider(_commands).AddFilter<CommandLog>(CommandLog.Category, LogLevel.Information));
        // These tests run the work of a start themselves, so the one of the application must not run at the same time.
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(HourAchievementsWorker)));
    }

    /// <summary>One entry for each command sent to the database.</summary>
    private sealed class CommandLog : ILoggerProvider, ILogger
    {
        public const string Category = "Microsoft.EntityFrameworkCore.Database.Command";
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Clear() => Interlocked.Exchange(ref _count, 0);

        public ILogger CreateLogger(string categoryName) => categoryName == Category ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name?.EndsWith("CommandExecuted", StringComparison.Ordinal) == true)
            {
                Interlocked.Increment(ref _count);
            }
        }

        public void Dispose()
        {
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Only_counters_without_a_known_maximum_get_legendary_and_unique_goals()
    {
        string[] counters =
        [
            "fish", "harpoon", "weaponHunts", "melee", "collected", "mined", "diamonds", "debris", "crafted", "pickedUp",
            "toolsBroken", "walked", "swum", "sailed", "ridden", "glided", "mobs", "dragons", "withers", "raids", "damage",
            "jumps", "deaths", "sleeps", "trades", "bred", "fished", "chests", "enchanted", "playtime", "climbed",
            "rdr2Kills", "rdr2Headshots", "rdr2Hits", "rdr2Disarms", "rdr2Hatshots", "rdr2Executions", "rdr2MeleeHits", "rdr2Counters",
            "rdr2Throws", "rdr2FurthestKill", "rdr2DeadEye", "rdr2Lassoed", "rdr2Hogtied", "rdr2Skinned", "rdr2Tracked", "rdr2Fish",
            "rdr2FishWeight", "rdr2Plants", "rdr2Crafted", "rdr2Provisions", "rdr2Medicine", "rdr2Ridden", "rdr2Walked", "rdr2Looted",
            "rdr2Ambushes", "rdr2Freefalls",
        ];

        foreach (var (metric, ladder) in MetricLadders.All)
        {
            var highest = ladder.Steps.Select(step => step.Difficulty).ToList();
            // The counters of the automatic reader have no known maximum either.
            // Of the automatic reader, the level and the best marks but the score end in legendary, and collections in hard.
            // Things found or done, one by one, have a known end.
            if (metric.StartsWith("auto:found:", StringComparison.Ordinal) || metric.StartsWith("auto:done:", StringComparison.Ordinal))
            {
                Assert.True(highest[^1] == AchievementDifficulty.Epic, metric);
            }
            else if (metric.StartsWith("auto:set:", StringComparison.Ordinal))
            {
                Assert.True(highest[^1] == AchievementDifficulty.Hard, metric);
            }
            else if (metric == "auto:level" || (metric.StartsWith("auto:best:", StringComparison.Ordinal) && metric != "auto:best:score"))
            {
                Assert.True(highest[^1] == AchievementDifficulty.Legendary, metric);
            }
            else if (counters.Contains(metric) || metric.StartsWith("auto:", StringComparison.Ordinal))
            {
                Assert.Equal([AchievementDifficulty.Legendary, AchievementDifficulty.Unique], highest.TakeLast(2));
            }
            else
            {
                Assert.True(highest[^1] == AchievementDifficulty.Epic, metric);
            }

            Assert.True(ladder.Steps.Zip(ladder.Steps.Skip(1)).All(pair => pair.First.Target < pair.Second.Target), metric);
        }
    }

    [Fact]
    public void The_hour_goals_of_2000_and_5000_hours_are_legendary_and_unique()
    {
        var goals = HourLadder.For("igdb:1", new() { Id = 1, IsEndless = true }).ToDictionary(goal => goal.Target, goal => goal.Difficulty);

        Assert.Equal(
            (AchievementDifficulty.Epic, AchievementDifficulty.Legendary, AchievementDifficulty.Unique),
            (goals[1000], goals[2000], goals[5000]));
    }

    [Fact]
    public void Medals_of_hard_and_epic_achievements_count_the_higher_difficulties()
    {
        var completed = Enum.GetValues<AchievementDifficulty>().ToDictionary(difficulty => difficulty, difficulty => 1 << (int)difficulty);
        var library = new LibraryFacts([], completed, 1);

        Assert.Equal(4 + 8 + 16 + 32 + 64, Medal.All.Single(medal => medal.Id == "hard").Value(library));
        Assert.Equal(8 + 16 + 32 + 64, Medal.All.Single(medal => medal.Id == "epic").Value(library));
    }

    [Fact]
    public async Task General_goals_have_the_targets_and_difficulties_of_the_plan()
    {
        var (user, _) = await SeedUsersAsync();

        var goals = await GeneralAsync(user);

        Assert.Equal(["games", "totalHours", "completeGames", "dedicatedGames"], goals.Select(group => Text(group, "id")));
        // Target, difficulty, XP and tier of each goal. The difficulty is not sent: it is the one that gives that XP.
        Assert.Equal(
            [
                "games 5:easy:50:1 10:easy:50:2 25:medium:100:3 50:medium:100:4 100:hard:250:5 200:epic:600:6 300:epic:600:6 " +
                    "500:legendary:1200:7 750:legendary:1200:7 1000:unique:2500:8 2000:unique:2500:8 5000:godGamer:5000:9 10000:godGamer:5000:9",
                "totalHours 50:easy:50:1 100:easy:50:1 250:medium:100:2 500:medium:100:3 1000:hard:250:4 2500:hard:250:5 5000:epic:600:6 " +
                    "10000:epic:600:6 20000:legendary:1200:7 50000:unique:2500:8 100000:godGamer:5000:9",
                "completeGames 1:medium:100:1 3:hard:250:2 5:hard:250:3 10:epic:600:6 25:legendary:1200:7 50:unique:2500:8 100:godGamer:5000:9",
                "dedicatedGames 1:medium:100:1 3:hard:250:2 5:hard:250:3 10:epic:600:6 25:legendary:1200:7 50:unique:2500:8 100:godGamer:5000:9",
            ],
            goals.Select(group => $"{Text(group, "id")} {string.Join(' ', Goals(group).Select(goal =>
                $"{goal.GetProperty("target").GetInt64()}:{DifficultyOf(goal.GetProperty("xp").GetInt32())}:{goal.GetProperty("xp").GetInt32()}:{goal.GetProperty("tier").GetInt32()}"))}"));
        Assert.Equal([19150, 10700, 9900, 9900], goals.Select(group => group.GetProperty("totalXp").GetInt32()));
        Assert.All(goals, group => Assert.Equal((0L, 0, 0),
            (group.GetProperty("value").GetInt64(), group.GetProperty("tier").GetInt32(), group.GetProperty("earnedXp").GetInt32())));
    }

    [Theory]
    // Two goals in one tier: the first gives its XP at once, and the tier only comes with the second.
    [InlineData("totalHours", 49, 0, 0)]
    [InlineData("totalHours", 50, 0, 50)]
    [InlineData("totalHours", 100, 1, 100)]
    [InlineData("totalHours", 5000, 5, 1400)]
    [InlineData("totalHours", 10_000, 6, 2000)]
    [InlineData("totalHours", 100_000, 9, 10_700)]
    [InlineData("games", 200, 5, 1150)]
    [InlineData("games", 300, 6, 1750)]
    // Tiers that a group does not have are skipped.
    [InlineData("completeGames", 5, 3, 600)]
    [InlineData("completeGames", 9, 3, 600)]
    [InlineData("completeGames", 10, 6, 1200)]
    [InlineData("dedicatedGames", 100, 9, 9900)]
    public void The_tier_is_the_highest_with_all_its_goals_reached(string id, long value, int tier, int earnedXp)
    {
        var group = GeneralAchievementDto.From(id, value);

        Assert.Equal((value, tier, earnedXp), (group.Value, group.Tier, group.EarnedXp));
    }

    [Fact]
    public void Every_general_goal_gives_its_xp_and_tier_exactly_at_its_target()
    {
        // Target, tier and XP of the plan: easy 50, medium 100, hard 250, epic 600, legendary 1200, unique 2500, god gamer 5000.
        (string Id, (long Target, int Tier, int Xp)[] Goals)[] plan =
        [
            ("games", [(5, 1, 50), (10, 2, 50), (25, 3, 100), (50, 4, 100), (100, 5, 250), (200, 6, 600), (300, 6, 600),
                (500, 7, 1200), (750, 7, 1200), (1000, 8, 2500), (2000, 8, 2500), (5000, 9, 5000), (10_000, 9, 5000)]),
            ("totalHours", [(50, 1, 50), (100, 1, 50), (250, 2, 100), (500, 3, 100), (1000, 4, 250), (2500, 5, 250), (5000, 6, 600),
                (10_000, 6, 600), (20_000, 7, 1200), (50_000, 8, 2500), (100_000, 9, 5000)]),
            ("completeGames", [(1, 1, 100), (3, 2, 250), (5, 3, 250), (10, 6, 600), (25, 7, 1200), (50, 8, 2500), (100, 9, 5000)]),
            ("dedicatedGames", [(1, 1, 100), (3, 2, 250), (5, 3, 250), (10, 6, 600), (25, 7, 1200), (50, 8, 2500), (100, 9, 5000)]),
        ];

        foreach (var (id, goals) in plan)
        {
            var values = goals.SelectMany(goal => new[] { goal.Target - 1, goal.Target }).Append(0).Append(goals[^1].Target * 3);
            foreach (var value in values)
            {
                // A tier is earned when the last of its goals is reached.
                var tier = goals.GroupBy(goal => goal.Tier).Where(group => value >= group.Max(goal => goal.Target))
                    .Select(group => group.Key).DefaultIfEmpty().Max();
                var xp = goals.Where(goal => value >= goal.Target).Sum(goal => goal.Xp);
                var actual = GeneralAchievementDto.From(id, value);

                Assert.Equal((id, value, value, tier, xp), (id, value, actual.Value, actual.Tier, actual.EarnedXp));
                Assert.Equal(goals, actual.Goals.Select(goal => (goal.Target, goal.Tier, goal.Xp)));
            }
        }
    }

    [Fact]
    public async Task Xp_and_level_of_several_libraries_are_the_sum_of_the_reached_goals_and_removing_a_game_lowers_them()
    {
        var (small, large) = await SeedUsersAsync();
        // Seeded straight in the database, so that the only XP is that of the general goals.
        var games = await SeedGamesAsync(small, 10, 600);
        await SeedGamesAsync(large, 25, 6000);

        // Games 5 and 10, hours 50 and 100.
        Assert.Equal((200L, 2), await XpAndLevelAsync(small));
        // Games up to 25 (200), hours up to 2500 (800) and dedicated games up to 25 (2400).
        Assert.Equal((3400L, 9), await XpAndLevelAsync(large));

        using (var delete = CreateAuthorizedRequest(HttpMethod.Delete, $"/api/library/{games[0]}", small))
        {
            using var response = await Client.SendAsync(delete, Token);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        // 9 games and 90 hours: the second goal of each is lost, and the tier of hours with it.
        var lowered = await GroupAsync(small, "totalHours");
        Assert.Equal((90L, 0, 50),
            (lowered.GetProperty("value").GetInt64(), lowered.GetProperty("tier").GetInt32(), lowered.GetProperty("earnedXp").GetInt32()));
        Assert.Equal((100L, 1), await XpAndLevelAsync(small));
        Assert.Equal((3400L, 9), await XpAndLevelAsync(large));
    }

    private async Task<(long Xp, int Level)> XpAndLevelAsync(User user)
    {
        var progress = await ReadAsync(user, "/api/library/progress");
        return (progress.GetProperty("xp").GetInt64(), progress.GetProperty("level").GetInt32());
    }

    [Fact]
    public async Task Dedicated_games_need_100_hours_and_a_repeated_game_counts_once()
    {
        var (user, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(user, "Long");
        var copy = await CreateGameAsync(user, "LONG!");
        await SetMinutesAsync(user, await CreateGameAsync(user, "Almost"), 5999);
        Assert.Equal(0, await ValueOfAsync(user, "dedicatedGames"));

        await SetMinutesAsync(user, first, 6000);
        await SetMinutesAsync(user, copy, 7000);

        Assert.Equal(1, await ValueOfAsync(user, "dedicatedGames"));
    }

    [Fact]
    public async Task Complete_games_need_the_whole_steam_set_of_their_copies_together()
    {
        var (user, other) = await SeedUsersAsync();
        int app = NewApp(), second = NewApp();
        var set = await SteamSetAsync(app, 2);
        var secondSet = await SteamSetAsync(second, 1);
        var first = await LinkedAsync(user, "Same", app);
        var copy = await LinkedAsync(user, "SAME!", app);
        await LinkedAsync(user, "No set", NewApp());
        await EarnAsync(first, set[0]);
        Assert.Equal(0, await ValueOfAsync(user, "completeGames"));
        var before = await XpAsync(user);

        await EarnAsync(copy, set[1]);

        Assert.Equal(1, await ValueOfAsync(user, "completeGames"));
        // The medium achievement of Steam that was missing and the goal of one complete game.
        Assert.Equal(before + 200, await XpAsync(user));
        await EarnAsync(await LinkedAsync(user, "Another", second), secondSet[0]);
        Assert.Equal(2, await ValueOfAsync(user, "completeGames"));
        Assert.Equal(0, await ValueOfAsync(other, "completeGames"));

        // A new achievement, as with a DLC, takes the game out.
        var complete = await XpAsync(user);
        await SteamSetAsync(app, 1, firstTier: 3);
        Assert.Equal(1, await ValueOfAsync(user, "completeGames"));
        // Still one complete game, so the goal of one stays.
        Assert.Equal(complete, await XpAsync(user));
        await SteamSetAsync(second, 1, firstTier: 2);
        Assert.Equal(0, await ValueOfAsync(user, "completeGames"));
        Assert.Equal(complete - 100, await XpAsync(user));
    }

    [Fact]
    public async Task A_steam_game_under_two_titles_counts_once_in_the_four_values_and_medals_agree()
    {
        var (user, _) = await SeedUsersAsync();
        var app = NewApp();
        var set = await SteamSetAsync(app, 1);
        var first = await LinkedAsync(user, "Standard", app);
        var other = await LinkedAsync(user, "Definitive Edition", app);
        await SetMinutesAsync(user, first, 6000);
        await SetMinutesAsync(user, other, 7000);
        await EarnAsync(first, set[0]);

        Assert.Equal((1, 116, 1, 1), await ValuesAsync(user));
        var medals = (await ReadAsync(user, "/api/library/medals")).EnumerateArray()
            .ToDictionary(medal => Text(medal, "id"), medal => medal.GetProperty("value").GetInt64());
        Assert.Equal((1, 116, 1), (medals["games"], medals["hours"], medals["games100h"]));
    }

    [Fact]
    public async Task Titles_and_steam_games_join_in_a_chain()
    {
        var (user, _) = await SeedUsersAsync();
        int app = NewApp(), second = NewApp();
        foreach (var (title, linked) in new[] { ("One", app), ("Two", app), ("TWO!", second), ("Three", second), ("Apart", NewApp()) })
        {
            await SetMinutesAsync(user, await LinkedAsync(user, title, linked), 60);
        }

        Assert.Equal((2, 2, 0, 0), await ValuesAsync(user));
        Assert.Equal(2, (await ReadAsync(user, "/api/library/medals")).EnumerateArray()
            .Single(medal => Text(medal, "id") == "games").GetProperty("value").GetInt64());
    }

    [Fact]
    public async Task A_typed_title_is_the_same_game_as_its_only_catalogue_game()
    {
        var (user, _) = await SeedUsersAsync();
        var linked = await CreateGameAsync(user, "Known Game");
        var typed = await CreateGameAsync(user, "known game!");
        await SetMinutesAsync(user, linked, 6000);
        await SetMinutesAsync(user, typed, 6000);
        await using var context = CreateContext();
        var catalog = new CatalogGame { Id = Random.Shared.Next(1, int.MaxValue), RefreshedAt = DateTime.UtcNow, LengthReadAt = DateTime.UtcNow };
        context.CatalogGames.Add(catalog);
        await context.SaveChangesAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == linked)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, catalog.Id), Token);

        Assert.Equal((1, 100, 0, 1), await ValuesAsync(user));
    }

    [Fact]
    public async Task Copies_with_different_titles_complete_a_steam_set_together()
    {
        var (user, _) = await SeedUsersAsync();
        var app = NewApp();
        var set = await SteamSetAsync(app, 2);
        await EarnAsync(await LinkedAsync(user, "First name", app), set[0]);
        await EarnAsync(await LinkedAsync(user, "Second name", app), set[1]);

        Assert.Equal(1, await ValueOfAsync(user, "completeGames"));
    }

    [Theory]
    [InlineData("GameAchievements")]
    [InlineData("EarnedAchievements")]
    public async Task A_failure_in_one_game_or_user_does_not_stop_the_others(string table)
    {
        var (user, other) = await StartAsync();
        var first = await CreateGameAsync(user, $"Fails {Guid.NewGuid():N}");
        var second = await CreateGameAsync(other, $"Goes {Guid.NewGuid():N}");
        await UploadAsync(user, first, Encoding.UTF8.GetBytes("""{"jumps":10000000}"""));
        await UploadAsync(other, second, Encoding.UTF8.GetBytes("""{"jumps":10000000}"""));
        await AsBeforeTheNewGoalsAsync();
        await using var context = CreateContext();
        async Task<int> ReachedAsync() => await context.EarnedAchievements
            .Where(earned => (earned.LibraryEntryId == first || earned.LibraryEntryId == second)
                && (earned.GameAchievement!.Difficulty == AchievementDifficulty.Legendary || earned.GameAchievement.Difficulty == AchievementDifficulty.Unique))
            .Select(earned => earned.LibraryEntryId).Distinct().CountAsync(Token);
        // A sequence does not go back with the transaction, so only the first row fails.
        var trigger = """
            CREATE SEQUENCE fail_once_calls;
            CREATE FUNCTION fail_once() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF nextval('fail_once_calls') = 1 THEN RAISE EXCEPTION 'test failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_once BEFORE INSERT ON "TABLE" FOR EACH ROW EXECUTE FUNCTION fail_once();
            """.Replace("TABLE", table);
        await context.Database.ExecuteSqlRawAsync(trigger, Token);
        try
        {
            await CompleteStoredSetsAsync();

            Assert.Equal(1, await ReachedAsync());
            await CompleteStoredSetsAsync();
            Assert.Equal(2, await ReachedAsync());
        }
        finally
        {
            await context.Database.ExecuteSqlRawAsync("DROP FUNCTION fail_once() CASCADE; DROP SEQUENCE fail_once_calls;", Token);
        }
    }

    [Fact]
    public async Task Completing_the_stored_sets_keeps_the_earlier_date()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Jumps(10_000_000));
        await AsBeforeTheNewGoalsAsync();
        await CompleteStoredSetsAsync();
        await using var context = CreateContext();
        var uploaded = await context.SaveFiles.Where(save => save.LibraryEntryId == game).Select(save => save.UploadedAt).SingleAsync(Token);
        async Task SetDateAsync(AchievementDifficulty difficulty, DateTime date) => await context.EarnedAchievements
            .Where(earned => earned.LibraryEntryId == game && earned.GameAchievement!.Difficulty == difficulty)
            .ExecuteUpdateAsync(set => set.SetProperty(earned => earned.EarnedAt, date), Token);
        await SetDateAsync(AchievementDifficulty.Legendary, uploaded.AddDays(10));
        await SetDateAsync(AchievementDifficulty.Unique, uploaded.AddDays(-10));

        await CompleteStoredSetsAsync();

        var dates = await context.EarnedAchievements.AsNoTracking()
            .Where(earned => earned.LibraryEntryId == game && (earned.GameAchievement!.Difficulty == AchievementDifficulty.Legendary
                || earned.GameAchievement.Difficulty == AchievementDifficulty.Unique))
            .OrderBy(earned => earned.GameAchievement!.Tier).Select(earned => earned.EarnedAt).ToListAsync(Token);
        Assert.Equal([uploaded, uploaded.AddDays(-10)], dates);
    }

    [Fact]
    public async Task Stored_sets_get_the_new_goals_once_and_who_passed_them_earns_them_without_the_file()
    {
        var (user, other) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        var lower = await CreateGameAsync(other, "Minecraft");
        await UploadAsync(user, game, Jumps(10_000_000));
        await UploadAsync(user, game, Jumps(9_000_000));
        await UploadAsync(other, lower, Jumps(10));
        await using var context = CreateContext();
        var uploaded = await context.SaveFiles.Where(save => save.LibraryEntryId == game && save.Version == 1).Select(save => save.UploadedAt).SingleAsync(Token);
        await AsBeforeTheNewGoalsAsync();
        var old = await JumpsSetAsync();
        // Nothing left to read the save from, and no reader revision to read it again.
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.StorageKey, save => Guid.NewGuid()), Token);

        await CompleteStoredSetsAsync();
        var completed = await JumpsSetAsync();
        await CompleteStoredSetsAsync();

        Assert.Equal(completed, await JumpsSetAsync());
        Assert.Equal(old, completed.Take(old.Count));
        Assert.Equal(["Legendary", "Unique"], completed.Skip(old.Count).Select(goal => goal.Difficulty));
        Assert.Equal([old.Count + 1, old.Count + 2], completed.Skip(old.Count).Select(goal => goal.Tier));
        Assert.True(completed[old.Count].Target > old[^1].Target);
        var earned = await context.EarnedAchievements.AsNoTracking()
            .Where(candidate => (candidate.GameAchievement!.Difficulty == AchievementDifficulty.Legendary || candidate.GameAchievement.Difficulty == AchievementDifficulty.Unique)
                && candidate.GameAchievement.Metric == "jumps"
                && (candidate.LibraryEntryId == game || candidate.LibraryEntryId == lower))
            .Select(candidate => new { candidate.LibraryEntryId, candidate.EarnedAt }).ToListAsync(Token);
        Assert.Equal(2, earned.Count);
        Assert.All(earned, item => Assert.Equal((game, uploaded), (item.LibraryEntryId, item.EarnedAt)));
    }

    [Fact]
    public async Task A_new_save_also_adds_the_new_goals_to_a_stored_set()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Jumps(10));
        await AsBeforeTheNewGoalsAsync();
        var old = await JumpsSetAsync();

        await UploadAsync(user, game, Jumps(10_000_000));
        await UploadAsync(user, game, Jumps(10_000_000));

        var completed = await JumpsSetAsync();
        Assert.Equal(old.Count + 2, completed.Count);
        Assert.Equal(old, completed.Take(old.Count));
    }

    [Fact]
    public async Task Stored_metrics_of_another_reader_do_not_earn_the_goals_of_a_known_game()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Jumps(10));
        await UploadAsync(user, game, Encoding.UTF8.GetBytes("""{"jumps":10000000}"""));

        await CompleteStoredSetsAsync();

        await using var context = CreateContext();
        Assert.DoesNotContain(
            await context.EarnedAchievements.Where(earned => earned.LibraryEntryId == game).Select(earned => earned.GameAchievement!.Difficulty).ToListAsync(Token),
            difficulty => difficulty >= AchievementDifficulty.Legendary);
    }

    [Fact]
    public async Task Each_new_goal_of_games_is_reached_exactly_on_its_target()
    {
        var (user, other) = await SeedUsersAsync();
        var count = 0;
        foreach (var target in new[] { 300, 500, 750, 1000, 2000, 5000, 10_000 })
        {
            await SeedGamesAsync(user, target - 1 - count, 60);
            Assert.Equal(("inProgress", target - 1), await GoalAsync(user, "games", target));
            await SeedGamesAsync(user, 1, 60);
            Assert.Equal(("done", target), await GoalAsync(user, "games", target));
            count = target;
        }

        Assert.Equal(("locked", 0), await GoalAsync(other, "games", 300));
    }

    [Fact]
    public async Task Each_new_goal_of_hours_is_reached_exactly_on_its_target()
    {
        var (user, _) = await SeedUsersAsync();
        var game = (await SeedGamesAsync(user, 1, 1))[0];
        foreach (var target in new[] { 20_000, 50_000, 100_000 })
        {
            await SetRecordedMinutesAsync(game, target * 60 - 1);
            Assert.Equal(("inProgress", target - 1), await GoalAsync(user, "totalHours", target));
            await SetRecordedMinutesAsync(game, target * 60);
            Assert.Equal(("done", target), await GoalAsync(user, "totalHours", target));
        }
    }

    [Fact]
    public async Task Complete_and_dedicated_goals_are_reached_on_their_targets_and_xp_and_level_agree()
    {
        var (user, other) = await SeedUsersAsync();
        var count = 0;
        foreach (var target in new[] { 1, 3, 5, 10, 25, 50, 100 })
        {
            foreach (var game in await SeedGamesAsync(user, target - count, 6000))
            {
                var app = NewApp();
                var achievement = (await SteamSetAsync(app, 1))[0];
                await using var context = CreateContext();
                await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app), Token);
                await EarnAsync(game, achievement);
            }

            count = target;
            Assert.Equal(("done", target), await GoalAsync(user, "completeGames", target));
            Assert.Equal(("done", target), await GoalAsync(user, "dedicatedGames", target));
            // The value is exactly the target, so the next goal is still to reach.
            Assert.Equal(target, await ValueOfAsync(user, "completeGames"));
        }

        var progress = await ReadAsync(user, "/api/library/progress");
        var general = (await GeneralAsync(user)).Sum(group => group.GetProperty("earnedXp").GetInt64());
        // 100 medium achievements of Steam, each one once, and the goals.
        Assert.Equal(100 * 100 + general, progress.GetProperty("xp").GetInt64());
        Assert.Equal(PlayerLevel.From(100 * 100 + general).Level, progress.GetProperty("level").GetInt32());
        Assert.Equal(0, await XpAsync(other));
        Assert.Equal(0, await ValueOfAsync(other, "dedicatedGames"));
    }

    [Fact]
    public async Task Only_the_source_that_counts_makes_a_game_dedicated()
    {
        var (user, _) = await SeedUsersAsync();
        var game = (await SeedGamesAsync(user, 1, 5999))[0];
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.Include(candidate => candidate.PlayTimes).SingleAsync(candidate => candidate.Id == game, Token);
        entry.SetPlayTime(PlayTimeSource.Steam, 20_000, DateTime.UtcNow);
        await context.SaveChangesAsync(Token);
        Assert.Equal(("locked", 0), await GoalAsync(user, "dedicatedGames", 1));

        entry.SelectedPlayTimeSource = PlayTimeSource.Steam;
        await context.SaveChangesAsync(Token);

        Assert.Equal(("done", 1), await GoalAsync(user, "dedicatedGames", 1));
    }

    [Fact]
    public async Task General_list_does_not_ask_the_database_more_with_more_games()
    {
        var (user, _) = await SeedUsersAsync();
        async Task AddCompleteAsync(int games)
        {
            foreach (var game in await SeedGamesAsync(user, games, 6000))
            {
                var app = NewApp();
                var achievement = (await SteamSetAsync(app, 1))[0];
                await using var context = CreateContext();
                await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app), Token);
                await EarnAsync(game, achievement);
            }
        }

        async Task<int> CommandsAsync()
        {
            var lowest = int.MaxValue;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                _commands.Clear();
                await GeneralAsync(user);
                lowest = Math.Min(lowest, _commands.Count);
            }

            return lowest;
        }

        await AddCompleteAsync(1);
        var one = await CommandsAsync();
        await AddCompleteAsync(20);

        Assert.True(one > 0);
        Assert.Equal(one, await CommandsAsync());
    }

    [Fact]
    public async Task Two_starts_and_an_upload_at_once_add_each_step_once_and_keep_what_was_there()
    {
        var (user, other) = await StartAsync();
        var first = await CreateGameAsync(user, "Minecraft");
        var repeated = await CreateGameAsync(user, "MINECRAFT!");
        var removed = await CreateGameAsync(other, "Minecraft");
        var late = await CreateGameAsync(other, "MINECRAFT!");
        await UploadAsync(user, first, Jumps(10_000_000));
        await UploadAsync(user, repeated, Jumps(10_000_000));
        await UploadAsync(other, removed, Jumps(10_000_000));
        await AsBeforeTheNewGoalsAsync();
        using (var delete = CreateAuthorizedRequest(HttpMethod.Delete, $"/api/library/{removed}", other))
        {
            Assert.True((await Client.SendAsync(delete, Token)).IsSuccessStatusCode);
        }

        var old = await JumpsSetAsync();
        var earnedBefore = await EarnedAsync();
        var xp = await XpAsync(user);

        await Task.WhenAll(CompleteStoredSetsAsync(), CompleteStoredSetsAsync(), UploadAsync(other, late, Jumps(10)));

        var completed = await JumpsSetAsync();
        Assert.Equal(old.Count + 2, completed.Count);
        Assert.Equal(old, completed.Take(old.Count));
        var earnedAfter = await EarnedAsync();
        Assert.Empty(earnedBefore.Except(earnedAfter));
        // Two new steps for each of the two copies, and XP once for each step.
        var added = completed.Skip(old.Count).Select(goal => goal.Id).ToList();
        Assert.Equal(4, earnedAfter.Count(earned => added.Contains(earned.Achievement) && (earned.Game == first || earned.Game == repeated)));
        Assert.DoesNotContain(earnedAfter, earned => added.Contains(earned.Achievement) && earned.Game == late);
        Assert.Equal(xp + 1200 + 2500, await XpAsync(user));
    }

    [Fact]
    public void Extending_a_set_drawn_at_the_highest_targets_always_goes_up()
    {
        foreach (var (metric, ladder) in MetricLadders.All)
        {
            var steps = ladder.Steps.ToList();
            var stored = steps.TakeWhile(step => step.Difficulty <= AchievementDifficulty.Epic)
                .Select((step, index) => new GameAchievement { GameKey = "game", Metric = metric, Tier = index + 1, Target = step.Target, Difficulty = step.Difficulty })
                .ToList();
            for (var seed = 0; seed < 20; seed++)
            {
                var added = AchievementGenerator.Extend("game", stored, new Random(seed));

                Assert.Equal(steps.Count - stored.Count, added.Count);
                var targets = stored.Concat(added).Select(goal => goal.Target).ToList();
                Assert.True(targets.Zip(targets.Skip(1)).All(pair => pair.First < pair.Second), metric);
                Assert.All(added, goal => Assert.True(goal.Target <= steps[goal.Tier - 1].Target, metric));
            }
        }
    }

    private async Task<List<(int Game, int Achievement, DateTime At)>> EarnedAsync()
    {
        await using var context = CreateContext();
        var earned = await context.EarnedAchievements.AsNoTracking().ToListAsync(Token);
        return earned.Select(item => (item.LibraryEntryId, item.GameAchievementId, item.EarnedAt)).ToList();
    }

    private async Task<List<int>> SeedGamesAsync(User user, int count, int minutes)
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        var games = Enumerable.Range(0, count).Select(_ =>
        {
            var entry = new LibraryEntry
            {
                UserId = user.Id, Title = $"Seeded {Guid.NewGuid():N}", CreatedAt = now, UpdatedAt = now,
                SelectedPlayTimeSource = PlayTimeSource.Manual,
            };
            entry.SetPlayTime(PlayTimeSource.Manual, minutes, now);
            return entry;
        }).ToList();
        context.LibraryEntries.AddRange(games);
        await context.SaveChangesAsync(Token);
        return games.Select(game => game.Id).ToList();
    }

    private async Task SetRecordedMinutesAsync(int game, int minutes)
    {
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.Include(candidate => candidate.PlayTimes).SingleAsync(candidate => candidate.Id == game, Token);
        entry.SetPlayTime(PlayTimeSource.Manual, minutes, DateTime.UtcNow);
        await context.SaveChangesAsync(Token);
    }

    /// <summary>The state of one goal and the value of its group, which is not capped.</summary>
    private async Task<(string State, long Value)> GoalAsync(User user, string metric, long target)
    {
        var group = await GroupAsync(user, metric);
        Assert.Single(Goals(group), goal => goal.GetProperty("target").GetInt64() == target);
        var value = group.GetProperty("value").GetInt64();
        return (value >= target ? "done" : value > 0 ? "inProgress" : "locked", value);
    }

    private async Task<JsonElement> GroupAsync(User user, string metric) =>
        (await GeneralAsync(user)).Single(group => Text(group, "id") == metric);

    private static IEnumerable<JsonElement> Goals(JsonElement group) => group.GetProperty("goals").EnumerateArray();

    private static string DifficultyOf(int xp)
    {
        var difficulty = Enum.GetValues<AchievementDifficulty>().Single(candidate => AchievementXp.Of(candidate) == xp);
        return JsonSerializer.Serialize(difficulty).Trim('"');
    }

    private async Task<(long Games, long Hours, long Complete, long Dedicated)> ValuesAsync(User user) => (
        await ValueOfAsync(user, "games"), await ValueOfAsync(user, "totalHours"),
        await ValueOfAsync(user, "completeGames"), await ValueOfAsync(user, "dedicatedGames"));

    private static int NewApp() => Interlocked.Increment(ref _lastAppId);

    private async Task CompleteStoredSetsAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AchievementService>().CompleteStoredSetsAsync(Token);
    }

    private async Task AsBeforeTheNewGoalsAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync("""DELETE FROM "GameAchievements" WHERE "Difficulty" IN ('Legendary', 'Unique')""", Token);
    }

    private async Task<List<(int Id, int Tier, long Target, string Difficulty)>> JumpsSetAsync()
    {
        await using var context = CreateContext();
        var goals = await context.GameAchievements.AsNoTracking()
            .Where(goal => goal.GameKey == "minecraft" && goal.Metric == "jumps").OrderBy(goal => goal.Tier).ToListAsync(Token);
        return goals.Select(goal => (goal.Id, goal.Tier, goal.Target, goal.Difficulty.ToString())).ToList();
    }

    private async Task<List<int>> SteamSetAsync(int app, int size, int firstTier = 1)
    {
        await using var context = CreateContext();
        var goals = Enumerable.Range(firstTier, size).Select(tier => new GameAchievement
        {
            GameKey = $"steam:{app}", Metric = "steam", Tier = tier, Target = 1, Difficulty = AchievementDifficulty.Medium,
        }).ToList();
        context.GameAchievements.AddRange(goals);
        await context.SaveChangesAsync(Token);
        return goals.Select(goal => goal.Id).ToList();
    }

    private async Task<int> LinkedAsync(User user, string title, int app)
    {
        var game = await CreateGameAsync(user, title);
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app), Token);
        return game;
    }

    private async Task EarnAsync(int game, int achievement)
    {
        await using var context = CreateContext();
        context.EarnedAchievements.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievementId = achievement, EarnedAt = DateTime.UtcNow });
        await context.SaveChangesAsync(Token);
    }

    // Sets are shared by every user, so each test starts without them.
    private async Task<(User First, User Second)> StartAsync()
    {
        await using var context = CreateContext();
        await context.GameAchievements.ExecuteDeleteAsync(Token);
        return await SeedUsersAsync();
    }

    private static byte[] Jumps(int jumps) =>
        Encoding.UTF8.GetBytes("""{"stats":{"minecraft:custom":{"minecraft:jump":JUMPS}},"DataVersion":3955}""".Replace("JUMPS", jumps.ToString()));

    private async Task<List<JsonElement>> GeneralAsync(User user) =>
        (await ReadAsync(user, "/api/library/achievements/general")).EnumerateArray().ToList();

    private async Task<long> ValueOfAsync(User user, string metric) => (await GroupAsync(user, metric)).GetProperty("value").GetInt64();

    private async Task<long> XpAsync(User user) => (await ReadAsync(user, "/api/library/progress")).GetProperty("xp").GetInt64();

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;

    private async Task<JsonElement> ReadAsync(User user, string uri)
    {
        using var response = await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, uri, user), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private async Task<int> CreateGameAsync(User user, string title)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title });
        using var response = await Client.SendAsync(request, Token);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetInt32();
    }

    private async Task SetMinutesAsync(User user, int game, int minutes)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours", user);
        request.Content = JsonContent.Create(new { minutes });
        using var response = await Client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task UploadAsync(User user, int game, byte[] content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", "game.sav" } };
        using var response = await Client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
