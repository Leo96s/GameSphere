#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class HourAchievementTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private static int _lastGameId = 700_000;
    private readonly StubIgdbHandler _igdb = new();
    private readonly FlakyTimesHandler _flaky;
    private readonly int _gameId = Interlocked.Add(ref _lastGameId, 10);

    public HourAchievementTests(PostgreSqlFixture database) : base(database)
    {
        _flaky = new FlakyTimesHandler(_igdb);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<CatalogOptions>(options =>
        {
            options.ClientId = "test-client";
            options.ClientSecret = "test-secret";
        });
        services.AddHttpClient(IgdbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _flaky);
    }

    [Fact]
    public async Task Goals_follow_the_length_of_the_game()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$$"""[{"id":{{{_gameId}}},"name":"Dave","expansions":[{"id":{{{_gameId + 1}}},"name":"In the Jungle"}],"dlcs":[{"id":{{{_gameId + 2}}},"name":"No data"}]}]""";
        _igdb.Times = $$$"""
            [{"game_id":{{{_gameId}}},"hastily":81000,"normally":100800,"completely":172800},{"game_id":{{{_gameId + 1}}},"normally":3600}]
            """;

        var game = await CreateAsync(owner, "Dave", _gameId);

        Assert.Equal([2, 5, 10, 30, 50, 80, 100], await GoalsAsync(owner, game));
        var length = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}"))).GetProperty("length");
        Assert.Equal((1350, 1680, 2880), (Number(length, "storyMinutes"), Number(length, "normalMinutes"), Number(length, "completeMinutes")));
        Assert.False(length.GetProperty("isEndless").GetBoolean());
        var addOn = Assert.Single(length.GetProperty("addOns").EnumerateArray());
        Assert.Equal(("In the Jungle", 60), (addOn.GetProperty("name").GetString(), Number(addOn, "minutes")));
    }

    [Theory]
    [InlineData("""[{"slug":"massively-multiplayer-online-mmo"}]""", """{"normally":175000,"completely":28800}""", 5000)]
    [InlineData("[]", """{"completely":72000}""", 50)]
    [InlineData("[]", """{"hastily":3600}""", 10)]
    [InlineData("[]", """{"completely":750000}""", 500)]
    [InlineData("[]", "{}", 200)]
    public async Task Last_goal_depends_on_the_game(string modes, string times, int last)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Any","game_modes":{{modes}}}]""";
        _igdb.Times = $"[{times.Replace("{", $"{{\"game_id\":{_gameId},").Replace(",}", "}")}]";

        var goals = await GoalsAsync(owner, await CreateAsync(owner, "Any", _gameId));

        Assert.Equal(last, goals[^1]);
    }

    [Fact]
    public async Task Hours_that_count_earn_and_take_back_the_achievements()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateAsync(owner, "Typed by hand");
        var foreign = await CreateAsync(other, "Typed by hand");

        await HoursAsync(owner, game, 31 * 60);

        Assert.Equal([10, 30], await DoneAsync(owner, game));
        Assert.Empty(await DoneAsync(other, foreign));
        var list = await AchievementsAsync(owner, game);
        Assert.Equal(31, list.GetProperty("items").EnumerateArray().Single(item => Number(item, "target") == 50).GetProperty("progress").GetInt32());
        var progress = await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress"));
        Assert.Equal((100, 2), (Number(progress, "xp"), Number(progress, "completed")));
        var card = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library"))).GetProperty("items")[0].GetProperty("progress");
        Assert.Equal((2, list.GetProperty("total").GetInt32()), (Number(card, "completed"), Number(card, "total")));

        // A typing mistake must not leave XP behind.
        await HoursAsync(owner, game, 11 * 60);
        Assert.Equal([10], await DoneAsync(owner, game));
    }

    [Fact]
    public async Task Another_status_keeps_the_hours_and_their_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateAsync(owner, "Old title");
        await HoursAsync(owner, game, 600);

        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/status", new { status = "abandoned" }));

        Assert.Equal([10], await DoneAsync(owner, game));
        await using var context = CreateContext();
        Assert.Equal(1, await context.EarnedAchievements.CountAsync(earned => earned.LibraryEntryId == game, Token));
    }

    [Fact]
    public async Task Missing_lengths_are_read_later_without_blocking_the_game()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Later"}]""";
        _igdb.Times = "not json";
        var game = await CreateAsync(owner, "Later", _gameId);
        await HoursAsync(owner, game, 600);
        Assert.Empty(await GoalsAsync(owner, game));

        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CatalogRefresher>().RefreshOldAsync(Token);

        Assert.Equal([2, 5, 10, 30, 50], await GoalsAsync(owner, game));
        Assert.Equal([2, 5, 10], await DoneAsync(owner, game));
    }

    [Fact]
    public async Task Whole_library_gives_general_achievements_with_xp()
    {
        var (owner, _) = await SeedUsersAsync();
        for (var number = 0; number < 6; number++)
        {
            var game = await CreateAsync(owner, $"Game {number}");
            // The last one was never really played, so it does not count as a game.
            await HoursAsync(owner, game, number < 5 ? 600 : 59);
        }

        var general = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/achievements/general"))).EnumerateArray().ToList();

        var done = Reached(general);
        Assert.Equal([("games", 5), ("totalHours", 50)], done);
        // Two of 50 XP for the library, and one of 50 XP in each of the five games.
        Assert.Equal(350, Number(await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress")), "xp"));
    }

    // Criterion 28: changing or removing the catalogue game of an entry.
    [Fact]
    public async Task Another_catalogue_game_moves_the_achievements_to_its_goals_and_leaves_nothing_behind()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Short"},{"id":{{_gameId + 1}},"name":"Long"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000},{"game_id":{{_gameId + 1}},"completely":1440000}]""";
        var game = await CreateAsync(owner, "Mine", _gameId);
        await HoursAsync(owner, game, 600);
        Assert.Equal([2, 5, 10], await DoneAsync(owner, game));

        // No request changes the link of a game any more, so it is changed in the database.
        await CreateAsync(owner, "Other", _gameId + 1);
        await RelinkAsync(game, _gameId + 1);

        Assert.Equal([10, 30, 50, 80, 100, 150, 200, 500, 750, 1000], await GoalsAsync(owner, game));
        Assert.Equal([10], await DoneAsync(owner, game));
        Assert.Equal([$"igdb:{_gameId + 1}"], await EarnedKeysAsync(game));
    }

    [Fact]
    public async Task Removing_the_catalogue_game_moves_the_achievements_to_the_goals_of_the_title()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Short"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        var game = await CreateAsync(owner, $"Mine {_gameId}", _gameId);
        await HoursAsync(owner, game, 6000);
        Assert.Equal([2, 5, 10, 30, 50], await DoneAsync(owner, game));

        await RelinkAsync(game, null);

        Assert.Equal([10, 30, 50, 80, 100, 150, 200], await GoalsAsync(owner, game));
        Assert.Equal([10, 30, 50, 80, 100], await DoneAsync(owner, game));
        Assert.DoesNotContain(await EarnedKeysAsync(game), key => key.StartsWith("igdb:", StringComparison.Ordinal));
        Assert.Equal(5, (await EarnedKeysAsync(game)).Count);
    }

    private async Task RelinkAsync(int game, int? catalogId)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await context.LibraryEntries.Where(entry => entry.Id == game).Select(entry => entry.UserId).SingleAsync(Token);
        await using var transaction = await context.LockUserAsync(userId, Token);
        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, catalogId), Token);
        await scope.ServiceProvider.GetRequiredService<HourAchievements>().SyncAsync(game, Token);
        await transaction.CommitAsync(Token);
    }

    // Criteria 27 and 28: entries that already had hours before this version.
    [Fact]
    public async Task Entries_from_before_this_version_get_their_achievements_and_a_second_run_changes_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Catalogue"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        var typed = await CreateAsync(owner, $"Typed {_gameId}");
        var catalogue = await CreateAsync(owner, $"Catalogue {_gameId}", _gameId);
        await HoursAsync(owner, typed, 600);
        await HoursAsync(owner, catalogue, 600);
        await using (var context = CreateContext())
        {
            await context.EarnedAchievements.Where(earned => earned.GameAchievement!.Metric == HourLadder.Metric).ExecuteDeleteAsync(Token);
            await context.GameAchievements.Where(goal => goal.Metric == HourLadder.Metric).ExecuteDeleteAsync(Token);
        }

        await SyncAllAsync();
        Assert.Equal([10, 30, 50, 80, 100, 150, 200], await GoalsAsync(owner, typed));
        Assert.Equal([10], await DoneAsync(owner, typed));
        Assert.Equal([2, 5, 10, 30, 50], await GoalsAsync(owner, catalogue));
        Assert.Equal([2, 5, 10], await DoneAsync(owner, catalogue));
        var earned = await EarnedCountAsync();
        var goals = await GoalCountAsync();

        await SyncAllAsync();

        Assert.Equal((earned, goals), (await EarnedCountAsync(), await GoalCountAsync()));
    }

    // Criterion 29: a repeated game counts once for the XP and for the general achievements.
    [Fact]
    public async Task Same_game_twice_counts_once_for_xp_and_once_with_the_higher_hours_for_general_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = "[" + string.Join(',', Enumerable.Range(0, 5).Select(number => $$"""{"id":{{_gameId + number}},"name":"Game {{number}}"}""")) + "]";
        for (var number = 0; number < 5; number++)
        {
            await HoursAsync(owner, await CreateAsync(owner, $"Game {number}", _gameId + number), 600);
        }

        var copy = await CreateAsync(owner, "Game 0 again", _gameId);
        await HoursAsync(owner, copy, 3000);

        var done = Reached(await GeneralAsync(owner));
        // Four games with 10 h and the repeated one with 50 h, not with 10 h plus 50 h: 90 h and not 150 h.
        Assert.Equal([("games", 5), ("totalHours", 50)], done);
        // Hour goals: 10 h, 30 h and 50 h of the repeated game once (50 + 50 + 100), 10 h of each of the other four (200), and 100 of the library.
        Assert.Equal(500, await XpAsync(owner));
    }

    // The owner's decision of 21/12/2026: Dave the Diver has 2900 min and 360 min of add-on, so twice that is 108 h.
    [Fact]
    public async Task Dave_the_diver_ends_at_150_hours_and_that_goal_is_medium()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$$"""[{"id":{{{_gameId}}},"name":"Dave","expansions":[{"id":{{{_gameId + 1}}},"name":"In the Jungle"}]}]""";
        _igdb.Times = $$$"""[{"game_id":{{{_gameId}}},"completely":174000},{"game_id":{{{_gameId + 1}}},"normally":21600}]""";

        var game = await CreateAsync(owner, "Dave", _gameId);

        Assert.Equal([10, 30, 50, 80, 100, 150], await GoalsAsync(owner, game));
        var goal = (await AchievementsAsync(owner, game)).GetProperty("items").EnumerateArray().Single(item => Number(item, "target") == 150);
        Assert.Equal(100, Number(goal, "xp"));
    }

    // Criterion 28 with the lock of the user: a background sync must not read the hours before it holds the lock.
    [Fact]
    public async Task Background_sync_waits_for_the_lock_of_the_user_and_does_not_give_back_what_lower_hours_took()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateAsync(owner, "Waits");
        await HoursAsync(owner, game, 600);
        Assert.Equal([10], await DoneAsync(owner, game));

        await using var holder = CreateContext();
        await using var transaction = await holder.LockUserAsync(owner.Id, Token);
        await holder.PlayTimeRecords.Where(record => record.LibraryEntryId == game).ExecuteUpdateAsync(set => set.SetProperty(record => record.Minutes, 0), Token);
        await holder.EarnedAchievements.Where(earned => earned.LibraryEntryId == game).ExecuteDeleteAsync(Token);

        var sync = SyncAllAsync();
        await WaitForALockAsync();
        await transaction.CommitAsync(Token);
        await sync;

        Assert.Empty(await DoneAsync(owner, game));
        Assert.Empty(await EarnedKeysAsync(game));
    }

    private async Task WaitForALockAsync()
    {
        await using var context = CreateContext();
        var limit = Stopwatch.StartNew();
        while (limit.Elapsed < TimeSpan.FromSeconds(15))
        {
            var waiting = await context.Database
                .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'")
                .SingleAsync(Token);
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(20, Token);
        }

        Assert.Fail("The background sync did not wait for the lock of the user.");
    }

    // Criterion 29: the same game written by hand twice, with another case and a sign, is one game.
    [Fact]
    public async Task Titles_that_only_differ_in_case_and_signs_count_once_for_general_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        await HoursAsync(owner, await CreateAsync(owner, "Hades"), 30 * 60);
        await HoursAsync(owner, await CreateAsync(owner, "HADES!"), 40 * 60);

        var general = await GeneralAsync(owner);

        var total = general.Single(group => group.GetProperty("id").GetString() == "totalHours");
        Assert.Equal((40L, false), (total.GetProperty("value").GetInt64(), Reached(general).Any(goal => goal.Id == "totalHours")));
    }

    [Fact]
    public async Task General_achievements_belong_to_each_person()
    {
        var (owner, other) = await SeedUsersAsync();
        for (var number = 0; number < 5; number++)
        {
            await HoursAsync(owner, await CreateAsync(owner, $"Game {number}"), 600);
        }

        Assert.NotEmpty(Reached(await GeneralAsync(owner)));
        Assert.Empty(Reached(await GeneralAsync(other)));
        Assert.Equal(0, await XpAsync(other));
    }

    [Fact]
    public async Task Removing_a_game_takes_back_its_xp()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateAsync(owner, "Short-lived");
        await HoursAsync(owner, game, 600);
        Assert.Equal(50, await XpAsync(owner));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}")).StatusCode);

        Assert.Equal(0, await XpAsync(owner));
        Assert.Empty(await EarnedKeysAsync(game));
    }

    // Criterion 27: lengths that make no sense must not break the goals.
    [Theory]
    [InlineData("""{"completely":0}""", false, 200)]
    [InlineData("""{"normally":-100}""", false, 200)]
    [InlineData("""{"hastily":0,"normally":0,"completely":0}""", false, 200)]
    [InlineData("""{"completely":9000000000000}""", true, 5000)]
    public async Task Zero_negative_and_enormous_times_give_sensible_goals(string times, bool hasLength, int last)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Odd"}]""";
        _igdb.Times = $"[{times.Replace("{", $"{{\"game_id\":{_gameId},")}]";

        var game = await CreateAsync(owner, "Odd", _gameId);

        var details = await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}"));
        Assert.Equal(hasLength, details.TryGetProperty("length", out var length) && length.ValueKind != JsonValueKind.Null);
        Assert.Equal(last, (await GoalsAsync(owner, game))[^1]);
    }

    [Theory]
    [InlineData("""{"hastily":360000,"completely":36000}""")]
    [InlineData("""{"hastily":360000,"normally":36000}""")]
    [InlineData("""{"normally":360000,"completely":36000}""")]
    public async Task Story_longer_than_the_whole_game_is_not_shown_in_the_wrong_order(string times)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Odd"}]""";
        _igdb.Times = $"[{times.Replace("{", $"{{\"game_id\":{_gameId},")}]";

        var game = await CreateAsync(owner, "Odd", _gameId);

        var length = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}"))).GetProperty("length");
        var shown = new[] { "storyMinutes", "normalMinutes", "completeMinutes" }
            .Select(name => length.GetProperty(name)).Where(value => value.ValueKind == JsonValueKind.Number).Select(value => value.GetInt32()).ToList();
        Assert.Equal(shown.Order(), shown);
        var goals = await GoalsAsync(owner, game);
        Assert.Contains(goals[^1], new[] { 10, 30, 50, 80, 100, 150, 200, 500, 750, 1000, 2000, 5000 });
    }

    [Fact]
    public async Task Game_of_the_hand_made_endless_list_goes_to_5000_hours()
    {
        var (owner, _) = await SeedUsersAsync();
        // 1879 is in EndlessGames, and IGDB does not say that it is massively multiplayer.
        _igdb.Games = """[{"id":1879,"name":"Endless by hand","game_modes":[{"slug":"single-player"}]}]""";
        _igdb.Times = """[{"game_id":1879,"completely":36000}]""";

        var game = await CreateAsync(owner, "Endless by hand", 1879);

        var goals = await GoalsAsync(owner, game);
        Assert.Equal(5000, goals[^1]);
        Assert.True((await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}"))).GetProperty("length").GetProperty("isEndless").GetBoolean());
    }

    // Criterion 26. The "hang" case waits the real 5 s limit of CatalogService, because the limit is a constant of the product.
    [Theory]
    [InlineData("fail")]
    [InlineData("hang")]
    public async Task Game_is_added_when_IGDB_fails_or_is_too_slow_with_the_lengths_and_goals_come_later(string mode)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Slow"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        _flaky.Mode = mode;

        var waited = Stopwatch.StartNew();
        var game = await CreateAsync(owner, "Slow", _gameId);
        waited.Stop();

        // The limit is 5 s. Reaching the 8 s of the IGDB client would mean that the 5 s is not applied.
        Assert.True(waited.Elapsed < TimeSpan.FromSeconds(7), $"Adding the game took {waited.Elapsed}.");
        await HoursAsync(owner, game, 600);
        Assert.Empty(await GoalsAsync(owner, game));
        Assert.Empty(await DoneAsync(owner, game));

        _flaky.Mode = "";
        await RefreshAsync();

        Assert.Equal([2, 5, 10, 30, 50], await GoalsAsync(owner, game));
        Assert.Equal([2, 5, 10], await DoneAsync(owner, game));
    }

    [Fact]
    public async Task Game_that_left_IGDB_is_not_asked_for_forever_and_gets_the_goals_without_data()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Gone"}]""";
        _igdb.Times = "not json";
        var game = await CreateAsync(owner, "Gone", _gameId);
        await HoursAsync(owner, game, 600);
        _igdb.Games = "[]";
        _igdb.Times = "[]";

        await RefreshAsync();
        var queries = _igdb.Requests.Count;
        await RefreshAsync();

        Assert.Equal(queries, _igdb.Requests.Count);
        Assert.Equal([10, 30, 50, 80, 100, 150, 200], await GoalsAsync(owner, game));
        Assert.Equal([10], await DoneAsync(owner, game));
    }

    [Theory]
    [InlineData(144000, new[] { 2, 5, 10, 30, 50, 80 })]
    [InlineData(7200, new[] { 2, 5, 10, 30, 50 })]
    public async Task Length_older_than_a_week_is_read_again_and_goals_are_only_added(int newCompleteSeconds, int[] expected)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Old"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        var game = await CreateAsync(owner, "Old", _gameId);
        await HoursAsync(owner, game, 600);
        await using (var context = CreateContext())
        {
            await context.CatalogGames.Where(known => known.Id == _gameId).ExecuteUpdateAsync(
                set => set.SetProperty(known => known.RefreshedAt, DateTime.UtcNow.AddDays(-8)), Token);
        }

        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":{{newCompleteSeconds}}}]""";
        await RefreshAsync();

        Assert.Equal(expected, await GoalsAsync(owner, game));
        Assert.Equal([2, 5, 10], await DoneAsync(owner, game));
    }

    // Criterion 27: goals are created once, even with simultaneous requests.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_people_adding_and_changing_the_same_new_game_at_once_get_one_set_of_goals(bool inCatalogue)
    {
        var (first, second) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Twin"}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        var title = $"Twin {_gameId}";

        var created = await Task.WhenAll(new[] { first, second }.Select(user =>
            SendAsync(user, HttpMethod.Post, "/api/library", new { title, catalogId = inCatalogue ? _gameId : (int?)null })));
        Assert.All(created, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var games = await Task.WhenAll(created.Select(async response => Number(await ReadAsync(response), "id")));
        var changed = await Task.WhenAll(
            SendAsync(first, HttpMethod.Put, $"/api/library/{games[0]}/hours", new { minutes = 600 }),
            SendAsync(second, HttpMethod.Put, $"/api/library/{games[1]}/hours", new { minutes = 3000 }));
        Assert.All(changed, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        var goals = await GoalsAsync(first, games[0]);
        Assert.NotEmpty(goals);
        Assert.Equal(goals, await GoalsAsync(second, games[1]));
        await using var context = CreateContext();
        var stored = await context.GameAchievements.Where(goal => goal.Metric == HourLadder.Metric
            && context.EarnedAchievements.Any(earned => earned.GameAchievementId == goal.Id && (earned.LibraryEntryId == games[0] || earned.LibraryEntryId == games[1])))
            .Select(goal => goal.GameKey).Distinct().ToListAsync(Token);
        var key = Assert.Single(stored);
        Assert.Equal(goals.Count, await context.GameAchievements.CountAsync(goal => goal.Metric == HourLadder.Metric && goal.GameKey == key, Token));
    }

    [Fact]
    public async Task Traits_of_games_from_before_are_filled_after_a_failure_without_changing_goals_or_xp()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$"""[{"id":{{_gameId}},"name":"Before","genres":[{"slug":"shooter"}]}]""";
        _igdb.Times = $$"""[{"game_id":{{_gameId}},"completely":72000}]""";
        // IGDB fails on the lengths while the game is added: the traits came with the game and are kept.
        _flaky.Mode = "fail";
        var game = await CreateAsync(owner, "Before", _gameId);
        Assert.Equal(["shooter"], (await TraitsAsync())!.Tags);
        _flaky.Mode = "";
        await RefreshAsync();
        await HoursAsync(owner, game, 600);
        // As the migration leaves the games that were already there.
        await using (var context = CreateContext())
        {
            await context.Database.ExecuteSqlAsync($"""UPDATE "CatalogGames" SET "Traits" = NULL WHERE "Id" = {_gameId}""", Token);
        }

        var goals = await GoalsAsync(owner, game);
        var done = await DoneAsync(owner, game);
        var xp = await XpAsync(owner);
        var earned = await EarnedAsync();
        Assert.NotEmpty(done);
        Assert.Equal(0, await ShootersAsync());

        _igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);
        await Assert.ThrowsAsync<CatalogUnavailableException>(RefreshAsync);
        Assert.Null(await TraitsAsync());
        Assert.Equal(0, await ShootersAsync());

        await RefreshAsync();

        Assert.Equal(1, await ShootersAsync());
        Assert.Equal(goals, await GoalsAsync(owner, game));
        Assert.Equal(done, await DoneAsync(owner, game));
        Assert.Equal(xp, await XpAsync(owner));
        Assert.Equal(earned, await EarnedAsync());

        async Task<CatalogTraits?> TraitsAsync()
        {
            await using var context = CreateContext();
            return (await context.CatalogGames.SingleAsync(known => known.Id == _gameId, Token)).Traits;
        }

        async Task<List<(int, DateTime)>> EarnedAsync()
        {
            await using var context = CreateContext();
            return (await context.EarnedAchievements.Where(row => row.LibraryEntryId == game).OrderBy(row => row.GameAchievementId).ToListAsync(Token))
                .Select(row => (row.GameAchievementId, row.EarnedAt)).ToList();
        }

        async Task<int> ShootersAsync() => Number(
            (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/medals"))).EnumerateArray()
                .Single(medal => medal.GetProperty("id").GetString() == "shooter"), "value");
    }

    private async Task RefreshAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CatalogRefresher>().RefreshOldAsync(Token);
    }

    private async Task SyncAllAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<HourAchievements>().SyncAllAsync(Token);
    }

    private async Task<int> EarnedCountAsync()
    {
        await using var context = CreateContext();
        return await context.EarnedAchievements.CountAsync(Token);
    }

    private async Task<int> GoalCountAsync()
    {
        await using var context = CreateContext();
        return await context.GameAchievements.CountAsync(goal => goal.Metric == HourLadder.Metric, Token);
    }

    private async Task<List<string>> EarnedKeysAsync(int game)
    {
        await using var context = CreateContext();
        return await context.EarnedAchievements.Where(earned => earned.LibraryEntryId == game).Select(earned => earned.GameAchievement!.GameKey).ToListAsync(Token);
    }

    private static List<(string? Id, int Target)> Reached(IEnumerable<JsonElement> groups) => groups
        .SelectMany(group => group.GetProperty("goals").EnumerateArray()
            .Where(goal => group.GetProperty("value").GetInt64() >= goal.GetProperty("target").GetInt64())
            .Select(goal => (group.GetProperty("id").GetString(), goal.GetProperty("target").GetInt32())))
        .ToList();

    private async Task<List<JsonElement>> GeneralAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/achievements/general"))).EnumerateArray().ToList();

    private async Task<int> XpAsync(User user) =>
        Number(await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/progress")), "xp");

    /// <summary>Makes the lengths fail or hang, only when asked for.</summary>
    private sealed class FlakyTimesHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        public string Mode { get; set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Mode != "" && request.RequestUri!.AbsolutePath.EndsWith("/game_time_to_beats", StringComparison.Ordinal))
            {
                if (Mode == "hang")
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                return StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private async Task<int> CreateAsync(User user, string title, int? catalogId = null) =>
        Number(await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/library", new { title, catalogId })), "id");

    private async Task HoursAsync(User user, int game, int minutes) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes }));

    private async Task<JsonElement> AchievementsAsync(User user, int game) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"));

    private async Task<List<int>> GoalsAsync(User user, int game) =>
        (await AchievementsAsync(user, game)).GetProperty("items").EnumerateArray().Select(item => Number(item, "target")).ToList();

    private async Task<List<int>> DoneAsync(User user, int game) =>
        (await AchievementsAsync(user, game)).GetProperty("items").EnumerateArray().Where(IsDone).Select(item => Number(item, "target")).ToList();

    private static bool IsDone(JsonElement item) => item.GetProperty("state").GetString() == "done";

    private static int Number(JsonElement item, string name) => item.GetProperty(name).GetInt32();

    private async Task<HttpResponseMessage> SendAsync(User user, HttpMethod method, string uri, object? body = null)
    {
        using var request = CreateAuthorizedRequest(method, uri, user);
        request.Content = body is null ? null : JsonContent.Create(body);
        return await Client.SendAsync(request, Token);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Token)}");
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }
}
