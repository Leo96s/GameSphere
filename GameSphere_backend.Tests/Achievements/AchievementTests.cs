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
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using GameSphere_backend.Tests.Saves;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class AchievementTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public AchievementTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        // Some tests run the work of a start themselves, so the one of the application must not run at the same time.
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(HourAchievementsWorker)));
    }

    [Fact]
    public async Task First_save_of_a_game_creates_the_set_and_the_next_user_gets_the_same()
    {
        var (first, second) = await StartAsync();
        var game = await CreateGameAsync(first, "Minecraft");
        Assert.Empty(Items(await AchievementsAsync(first, game)));

        await UploadAsync(first, game, Minecraft(jumps: 5000));
        var created = await AchievementsAsync(first, game);
        var copy = await AchievementsAsync(second, await CreateGameAsync(second, "minecraft"));

        Assert.True(Items(created).Count > 50);
        Assert.Equal(Items(created).Select(Definition), Items(copy).Select(Definition));
        Assert.All(Items(copy), item => Assert.Equal("locked", Text(item, "state")));
        Assert.Contains(Items(created), item => Text(item, "state") == "done");
    }

    [Fact]
    public async Task Library_shows_the_progress_of_each_game()
    {
        var (owner, other) = await StartAsync();
        var game = await CreateGameAsync(owner, "Minecraft");
        var untouched = await CreateGameAsync(other, "minecraft");
        await UploadAsync(owner, game, Minecraft(jumps: 5000));
        var achievements = await AchievementsAsync(owner, game);

        var listed = await ProgressOfAsync(owner, "/api/library", isList: true);
        var read = await ProgressOfAsync(owner, $"/api/library/{game}", isList: false);
        var fresh = await ProgressOfAsync(other, $"/api/library/{untouched}", isList: false);

        Assert.All(new[] { listed, read }, progress =>
        {
            Assert.Equal(achievements.GetProperty("completed").GetInt32(), progress.GetProperty("completed").GetInt32());
            Assert.Equal(achievements.GetProperty("total").GetInt32(), progress.GetProperty("total").GetInt32());
            Assert.Equal(JsonValueKind.String, progress.GetProperty("lastSaveAt").ValueKind);
        });
        Assert.Equal(0, fresh.GetProperty("completed").GetInt32());
        Assert.Equal(achievements.GetProperty("total").GetInt32(), fresh.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, fresh.GetProperty("lastSaveAt").ValueKind);
    }

    [Fact]
    public async Task Recent_achievements_are_only_the_last_ones_of_the_owner()
    {
        var (owner, other) = await StartAsync();
        var game = await CreateGameAsync(owner, "Minecraft");
        await UploadAsync(owner, game, Minecraft(jumps: 5000));
        await UploadAsync(owner, game, Minecraft(jumps: 90_000));

        var recent = await RecentAsync(owner);

        Assert.InRange(recent.Count, 1, 6);
        Assert.All(recent, item =>
        {
            Assert.Equal(game, item.GetProperty("gameId").GetInt32());
            Assert.Equal("Minecraft", Text(item, "gameTitle"));
            Assert.Equal("done", Text(item.GetProperty("achievement"), "state"));
        });
        var dates = recent.Select(item => item.GetProperty("achievement").GetProperty("earnedAt").GetDateTime()).ToList();
        Assert.Equal(dates.OrderDescending(), dates);
        Assert.Equal("jumps", Text(recent[0].GetProperty("achievement"), "metric"));
        Assert.Empty(await RecentAsync(other));
    }

    private async Task<List<JsonElement>> RecentAsync(User user) =>
        (await ReadAsync(await GetAsync(user, "/api/library/achievements/recent"))).EnumerateArray().ToList();

    private async Task<JsonElement> ProgressOfAsync(User user, string uri, bool isList)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, uri, user);
        var body = await (await Client.SendAsync(request, Token)).Content.ReadFromJsonAsync<JsonElement>(Token);
        return (isList ? body.GetProperty("items")[0] : body).GetProperty("progress");
    }

    [Fact]
    public async Task New_information_adds_achievements_without_changing_the_old_ones()
    {
        var (first, second) = await StartAsync();
        var game = await CreateGameAsync(first, "Indie game");
        await UploadAsync(first, game, Json("""{"deaths":3}"""));
        var before = Items(await AchievementsAsync(first, game)).Select(Definition).ToList();

        await UploadAsync(second, await CreateGameAsync(second, "Indie Game!"), Json("""{"deaths":1,"jumps":10}"""));
        var after = Items(await AchievementsAsync(first, game)).Select(Definition).ToList();

        Assert.True(after.Count > before.Count);
        Assert.Empty(before.Except(after));
    }

    [Fact]
    public async Task Simultaneous_first_saves_create_one_set()
    {
        var (first, second) = await StartAsync();
        var games = new[] { (first, await CreateGameAsync(first, "Minecraft")), (second, await CreateGameAsync(second, "Minecraft")) };

        var responses = await Task.WhenAll(games.Select(game => UploadAsync(game.Item1, game.Item2, Minecraft(1))));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        await using var context = CreateContext();
        Assert.False(await context.GameAchievements.GroupBy(item => new { item.GameKey, item.Metric, item.Tier }).AnyAsync(group => group.Count() > 1, Token));
        Assert.Equal(
            Items(await AchievementsAsync(first, games[0].Item2)).Select(Definition),
            Items(await AchievementsAsync(second, games[1].Item2)).Select(Definition));
    }

    [Fact]
    public async Task Xp_is_given_once_and_older_saves_take_nothing_away()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        var upload = await ReadAsync(await UploadAsync(user, game, Minecraft(jumps: 5000)));
        var unlocked = upload.GetProperty("unlocked").EnumerateArray().ToList();
        var progress = await ProgressAsync(user);

        var repeated = await ReadAsync(await UploadAsync(user, game, Minecraft(jumps: 5000)));
        var older = await ReadAsync(await UploadAsync(user, game, Minecraft(jumps: 1)));

        Assert.NotEmpty(unlocked);
        Assert.Equal(unlocked.Sum(item => item.GetProperty("xp").GetInt64()), progress.GetProperty("xp").GetInt64());
        Assert.Equal(unlocked.Count, progress.GetProperty("completed").GetInt32());
        Assert.Empty(repeated.GetProperty("unlocked").EnumerateArray());
        Assert.Empty(older.GetProperty("unlocked").EnumerateArray());
        Assert.Equal(progress.GetRawText(), (await ProgressAsync(user)).GetRawText());
        Assert.Equal(unlocked.Count, Items(await AchievementsAsync(user, game)).Count(item => Text(item, "state") == "done"));
    }

    [Fact]
    public async Task Same_game_twice_does_not_give_the_xp_twice_and_removing_it_takes_the_xp()
    {
        var (user, _) = await StartAsync();
        var first = await CreateGameAsync(user, "Minecraft");
        var second = await CreateGameAsync(user, "My other world");
        await UploadAsync(user, first, Minecraft(jumps: 5000));
        var once = (await ProgressAsync(user)).GetRawText();

        await UploadAsync(user, second, Minecraft(jumps: 5000));
        Assert.Equal(once, (await ProgressAsync(user)).GetRawText());
        await DeleteAsync(user, $"/api/library/{first}");
        Assert.Equal(once, (await ProgressAsync(user)).GetRawText());
        await DeleteAsync(user, $"/api/library/{second}");
        Assert.Equal(0, (await ProgressAsync(user)).GetProperty("xp").GetInt64());
        Assert.Equal(1, (await ProgressAsync(user)).GetProperty("level").GetInt32());
    }

    [Fact]
    public async Task Progress_uses_the_best_save_and_shows_the_state()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Minecraft(jumps: 5000));
        await UploadAsync(user, game, Minecraft(jumps: 7));

        var jumps = Items(await AchievementsAsync(user, game)).Where(item => Text(item, "metric") == "jumps").ToList();

        Assert.All(jumps, item =>
        {
            var target = item.GetProperty("target").GetInt64();
            Assert.Equal(Math.Min(5000, target), item.GetProperty("progress").GetInt64());
            Assert.Equal(target <= 5000 ? "done" : "inProgress", Text(item, "state"));
            Assert.Equal(target <= 5000, item.GetProperty("earnedAt").ValueKind != JsonValueKind.Null);
        });
        Assert.Contains(jumps, item => Text(item, "state") == "inProgress");
    }

    [Fact]
    public async Task Two_worlds_sent_one_after_the_other_keep_the_best_of_each_measure()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft: Java Edition");
        static byte[] World(int jumps, int deaths) => Json(
            """{"stats":{"minecraft:custom":{"minecraft:jump":JUMPS,"minecraft:deaths":DEATHS}},"DataVersion":4790}"""
                .Replace("JUMPS", jumps.ToString()).Replace("DEATHS", deaths.ToString()));

        await UploadAsync(user, game, World(jumps: 5000, deaths: 1));
        await UploadAsync(user, game, World(jumps: 7, deaths: 40));

        var items = Items(await AchievementsAsync(user, game));
        foreach (var (metric, best) in new[] { ("jumps", 5000L), ("deaths", 40L) })
        {
            var found = items.Where(item => Text(item, "metric") == metric).ToList();
            Assert.NotEmpty(found);
            Assert.All(found, item => Assert.Equal(
                Math.Min(best, item.GetProperty("target").GetInt64()), item.GetProperty("progress").GetInt64()));
        }
    }

    [Fact]
    public async Task Save_of_another_game_is_refused()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Minecraft(1));

        var response = await UploadAsync(user, game, SaveSamples.DaveTheDiver);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("save_other_game", Text(await ReadAsync(response), "code"));
    }

    [Fact]
    public async Task Changing_the_status_and_colour_of_a_game_keeps_its_achievements()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Indie game");
        await UploadAsync(user, game, Json("""{"deaths":300}"""));
        var before = Items(await AchievementsAsync(user, game)).Select(item => item.GetRawText()).ToList();
        foreach (var (part, body) in new (string, object)[] { ("status", new { status = "archived" }), ("color", new { color = "red" }) })
        {
            using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/{part}", user);
            request.Content = JsonContent.Create(body);
            Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(request, Token)).StatusCode);
        }

        Assert.Equal(before, Items(await AchievementsAsync(user, game)).Select(item => item.GetRawText()));
    }

    [Fact]
    public async Task Shared_set_never_contains_the_title_written_by_a_user()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Secret title");
        await UploadAsync(user, game, Json("""{"deaths":3}"""));

        await using var context = CreateContext();
        Assert.All(await context.GameAchievements.Select(item => item.GameKey).Distinct().ToListAsync(Token), key => Assert.DoesNotContain("secret", key));
    }

    [Fact]
    public async Task Achievements_of_another_user_look_missing()
    {
        var (owner, other) = await StartAsync();
        var game = await CreateGameAsync(owner, "Minecraft");
        await UploadAsync(owner, game, Minecraft(5000));

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(other, $"/api/library/{game}/achievements")).StatusCode);
        Assert.Equal(0, (await ProgressAsync(other)).GetProperty("xp").GetInt64());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/api/library/progress", Token)).StatusCode);
    }

    [Fact]
    public async Task Saves_stored_before_the_achievements_get_them_when_read_again()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Minecraft(jumps: 5000));
        await using var context = CreateContext();
        await context.EarnedAchievements.ExecuteDeleteAsync(Token);
        await context.GameAchievements.ExecuteDeleteAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.GameKey, (string?)null), Token);
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);

        Assert.True((await ProgressAsync(user)).GetProperty("xp").GetInt64() > 0);
        Assert.Contains(Items(await AchievementsAsync(user, game)), item => Text(item, "state") == "done");
    }

    [Fact]
    public async Task Reading_a_save_again_keeps_the_hour_achievements_and_their_xp()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Mine");
        await UploadAsync(user, game, SaveSamples.DaveTheDiver);
        using (var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours", user))
        {
            request.Content = JsonContent.Create(new { minutes = 600 });
            Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(request, Token)).StatusCode);
        }

        var xp = (await ProgressAsync(user)).GetProperty("xp").GetInt64();
        await using var context = CreateContext();
        Assert.Equal(1, await context.EarnedAchievements.CountAsync(earned => earned.GameAchievement!.Metric == "hours", Token));
        // Stored with the key of an unknown game, before the reader of the game existed.
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.GameKey, "title:old"), Token);
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);

        Assert.Equal(1, await context.EarnedAchievements.CountAsync(earned => earned.GameAchievement!.Metric == "hours", Token));
        Assert.True((await ProgressAsync(user)).GetProperty("xp").GetInt64() >= xp);
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_unlocks_the_completion_reached_and_an_older_one_takes_nothing()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Red Dead Redemption 2");

        var upload = await ReadAsync(await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)")));
        var older = await ReadAsync(await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (12.0%)")));

        Assert.Equal("red-dead-redemption-2", Text(upload, "reader"));
        Assert.Equal(8, upload.GetProperty("unlocked").GetArrayLength());
        Assert.Equal(950, upload.GetProperty("unlocked").EnumerateArray().Sum(item => item.GetProperty("xp").GetInt64()));
        Assert.Empty(older.GetProperty("unlocked").EnumerateArray());
        var items = Items(await AchievementsAsync(user, game));
        Assert.Equal(10, items.Count);
        Assert.Equal(8, items.Count(item => Text(item, "state") == "done"));
        Assert.Equal(950, (await ProgressAsync(user)).GetProperty("xp").GetInt64());
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_is_refused_in_the_game_of_another_reader()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, Minecraft(1));
        // The title says it is this game, but the page already belongs to a game with its own reader.
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.Title, "Red Dead Redemption 2"), Token);

        var response = await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("save_other_game", Text(await ReadAsync(response), "code"));
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_stored_without_a_reader_is_read_again_and_earns_achievements()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Red Dead Redemption 2");
        await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)"));
        await using var context = CreateContext();
        // The state left by the version of the application that did not have this reader.
        await context.EarnedAchievements.ExecuteDeleteAsync(Token);
        await context.GameAchievements.ExecuteDeleteAsync(Token);
        await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).ExecuteDeleteAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.GameKey, "title:old"), Token);
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReaderId, (string?)null).SetProperty(save => save.ReadRevision, 2), Token);

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);

        Assert.Equal(950, (await ProgressAsync(user)).GetProperty("xp").GetInt64());
        Assert.Equal(8, Items(await AchievementsAsync(user, game)).Count(item => Text(item, "state") == "done"));
    }

    [Fact]
    public async Task Red_dead_redemption_2_game_is_created_from_a_save_and_its_set_is_shared()
    {
        var (first, second) = await StartAsync();
        var newest = SaveSamples.RedDeadRedemption2("(Autosave) Secret Mission - I (87.6%) - 01/01/24 00:00:00");
        var identity = await ReadAsync(await SendSaveAsync(first, "/api/library/identify-save", newest, "SRDR30015"));
        var game = await CreateGameAsync(first, Text(identity, "gameTitle"));

        var response = await SendSaveAsync(first, $"/api/library/{game}/saves", newest, "SRDR30015");
        var upload = await response.Content.ReadAsStringAsync(Token);
        var before = Items(await AchievementsAsync(first, game)).Select(item => item.GetRawText()).ToList();
        var progress = (await ProgressAsync(first)).GetRawText();
        await SendSaveAsync(first, $"/api/library/{game}/saves", SaveSamples.RedDeadRedemption2("The Long Road (12.0%)"), "SRDR30001");
        var other = await CreateGameAsync(second, "red dead redemption 2");
        await UploadAsync(second, other, SaveSamples.RedDeadRedemption2("The Long Road (100.0%)"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.DoesNotContain("Secret Mission", upload);
        Assert.Equal(before, Items(await AchievementsAsync(first, game)).Select(item => item.GetRawText()));
        Assert.Equal(progress, (await ProgressAsync(first)).GetRawText());
        var mine = Items(await AchievementsAsync(first, game));
        var theirs = Items(await AchievementsAsync(second, other));
        Assert.Equal(mine.Select(Definition), theirs.Select(Definition));
        Assert.Equal(10, theirs.Count(item => Text(item, "state") == "done"));
    }

    [Theory]
    [InlineData("The Long Road (100.1%)", 0)]
    [InlineData("The Long Road", 0)]
    [InlineData("The Long Road (87.6%)", 1)]
    public async Task Damaged_red_dead_redemption_2_save_is_stored_without_progress(string title, int cut)
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Red Dead Redemption 2");

        var response = await UploadAsync(user, game, SaveSamples.RedDeadRedemption2(title)[..^cut]);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = await ReadAsync(response);
        Assert.Equal(JsonValueKind.Null, upload.GetProperty("reader").ValueKind);
        Assert.Empty(upload.GetProperty("unlocked").EnumerateArray());
        Assert.Empty(Items(await AchievementsAsync(user, game)));
        Assert.Equal(0, (await ProgressAsync(user)).GetProperty("xp").GetInt64());
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_keeps_the_hours_and_the_steam_achievements()
    {
        const int App = 1_174_180;
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Red Dead Redemption 2");
        await AddHoursAndSteamAsync(user, game, App);
        await using var context = CreateContext();
        async Task<List<string>> OthersAsync() => (await AchievementsAsync(user, game)).GetProperty("items").EnumerateArray()
            .Where(item => Text(item, "metric") != "completion").Select(item => item.GetRawText()).ToList();
        var others = await OthersAsync();
        var xp = (await ProgressAsync(user)).GetProperty("xp").GetInt64();

        await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)"));

        Assert.Equal(others, await OthersAsync());
        var after = (await ProgressAsync(user)).GetRawText();
        Assert.Equal(xp + 950, (await ProgressAsync(user)).GetProperty("xp").GetInt64());

        // The state left without this reader: the save gave no game to the page. Then the application starts.
        await context.EarnedAchievements.Where(earned => earned.GameAchievement!.Metric == SaveMetricKeys.Completion).ExecuteDeleteAsync(Token);
        await context.GameAchievements.Where(item => item.Metric == SaveMetricKeys.Completion).ExecuteDeleteAsync(Token);
        await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).ExecuteDeleteAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.GameKey, (string?)null), Token);
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReaderId, (string?)null).SetProperty(save => save.ReadRevision, 2), Token);
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);

        Assert.Equal(others, await OthersAsync());
        Assert.Equal(after, (await ProgressAsync(user)).GetRawText());
        Assert.Equal(8, Items(await AchievementsAsync(user, game)).Count(item => Text(item, "metric") == "completion" && Text(item, "state") == "done"));
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_is_accepted_by_its_game_that_was_read_as_unknown()
    {
        const int App = 1_174_180;
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Indie game");
        await AddHoursAndSteamAsync(user, game, App);
        var xp = (await ProgressAsync(user)).GetProperty("xp").GetInt64();
        await UploadAsync(user, game, Json("""{"deaths":300}"""));
        Assert.True((await ProgressAsync(user)).GetProperty("xp").GetInt64() > xp);
        // The state left by the version without this reader: the page of the game with the key of an unknown one.
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.Title, "Red Dead Redemption 2"), Token);
        Assert.StartsWith("title:", await context.LibraryEntries.Where(entry => entry.Id == game).Select(entry => entry.GameKey).SingleAsync(Token));

        var response = await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(950, (await ReadAsync(response)).GetProperty("unlocked").EnumerateArray().Sum(item => item.GetProperty("xp").GetInt64()));
        Assert.Equal(xp + 950, (await ProgressAsync(user)).GetProperty("xp").GetInt64());
        var earned = await context.EarnedAchievements.Where(item => item.LibraryEntryId == game)
            .Select(item => item.GameAchievement!.Metric).ToListAsync(Token);
        Assert.DoesNotContain(SaveMetricKeys.Deaths, earned);
        Assert.Contains(HourLadder.Metric, earned);
        Assert.Contains(SteamAchievementSets.Metric, earned);
        Assert.Equal(8, earned.Count(metric => metric == SaveMetricKeys.Completion));
    }

    [Fact]
    public async Task Red_dead_redemption_2_save_is_refused_in_an_unknown_game_and_takes_nothing()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user, "Indie game");
        await UploadAsync(user, game, Json("""{"deaths":300}"""));
        var before = (await AchievementsAsync(user, game)).GetRawText();
        var progress = (await ProgressAsync(user)).GetRawText();

        var response = await UploadAsync(user, game, SaveSamples.RedDeadRedemption2("The Long Road (87.6%)"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("save_other_game", Text(await ReadAsync(response), "code"));
        Assert.Equal(before, (await AchievementsAsync(user, game)).GetRawText());
        Assert.Equal(progress, (await ProgressAsync(user)).GetRawText());
    }

    private async Task AddHoursAndSteamAsync(User user, int game, int app)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours", user);
        request.Content = JsonContent.Create(new { minutes = 6000 });
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(request, Token)).StatusCode);
        await using var context = CreateContext();
        var steam = new GameAchievement
        {
            GameKey = SteamAchievementSets.KeyOf(app), Metric = SteamAchievementSets.Metric, Tier = 1, Target = 1,
            Difficulty = AchievementDifficulty.Epic,
        };
        context.Add(new SteamAchievement { AppId = app, ApiName = "a", NamePt = "a", NameEn = "a", GameAchievement = steam });
        context.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievement = steam, EarnedAt = DateTime.UtcNow });
        await context.SaveChangesAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app), Token);
    }

    private async Task<HttpResponseMessage> SendSaveAsync(User user, string uri, byte[] content, string fileName)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, uri, user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } };
        return await Client.SendAsync(request, Token);
    }

    // Sets are shared by every user, so each test starts without them.
    private async Task<(User First, User Second)> StartAsync()
    {
        await using var context = CreateContext();
        await context.GameAchievements.ExecuteDeleteAsync(Token);
        return await SeedUsersAsync();
    }

    private static byte[] Json(string json) => Encoding.UTF8.GetBytes(json);

    private static byte[] Minecraft(int jumps) =>
        Json("""{"stats":{"minecraft:custom":{"minecraft:jump":JUMPS}},"DataVersion":3955}""".Replace("JUMPS", jumps.ToString()));

    /// <summary>What came from saves. HourAchievementTests covers the achievements that every game has for its hours.</summary>
    private static List<JsonElement> Items(JsonElement achievements) =>
        achievements.GetProperty("items").EnumerateArray().Where(item => Text(item, "metric") != "hours").ToList();

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;

    private static (int, string, long, string) Definition(JsonElement item) =>
        (item.GetProperty("id").GetInt32(), Text(item, "metric"), item.GetProperty("target").GetInt64(), Text(item, "difficulty"));

    private async Task<JsonElement> AchievementsAsync(User user, int game) => await ReadAsync(await GetAsync(user, $"/api/library/{game}/achievements"));

    private async Task<JsonElement> ProgressAsync(User user) => await ReadAsync(await GetAsync(user, "/api/library/progress"));

    private Task<HttpResponseMessage> GetAsync(User user, string uri) => Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, uri, user), Token);

    private async Task DeleteAsync(User user, string uri) =>
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, uri, user), Token)).StatusCode);

    private async Task<HttpResponseMessage> UploadAsync(User user, int game, byte[] content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", "game.sav" } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<int> CreateGameAsync(User user, string title)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title });
        return (await ReadAsync(await Client.SendAsync(request, Token))).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
