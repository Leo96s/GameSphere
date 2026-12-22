#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

public sealed partial class SteamTests
{
    [Fact]
    public async Task Removing_the_steam_ones_leaves_save_and_hour_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        int first = NewApp(), second = NewApp();
        _steam.Achievements[first] = [new("a", 60)];
        _steam.Achievements[second] = [new("a", 1)];
        Unlock(first, ("a", Unlocked));
        Unlock(second, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, first);
        _steam.Games = [(first, $"G{first}", 6000), (second, $"G{second}", 6000)];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await UploadMinecraftAsync(owner, game);
        var saves = await DoneIdsAsync(owner, game, metric => metric is not ("hours" or "steam"));
        var hours = await DoneIdsAsync(owner, game, metric => metric == "hours");
        Assert.NotEmpty(saves);
        Assert.NotEmpty(hours);
        var without = await XpAsync(owner);

        await ReadAchievementsAsync(owner);
        Assert.Equal(without + 150, await XpAsync(owner));
        var card = (await GameAsync(owner, game)).GetProperty("progress").GetProperty("completed").GetInt32();
        Assert.Equal(saves.Count + hours.Count + 1, card);

        // The same game chosen again is not a change.
        await ReadAsync(await ChooseGameAsync(owner, game, first));
        Assert.Equal(without + 150, await XpAsync(owner));

        await ReadAsync(await ChooseGameAsync(owner, game, second));
        Assert.Equal(without, await XpAsync(owner));
        Assert.Equal(saves, await DoneIdsAsync(owner, game, metric => metric is not ("hours" or "steam")));
        Assert.Equal(hours, await DoneIdsAsync(owner, game, metric => metric == "hours"));

        await ReadAchievementsAsync(owner);
        await LinkAsync(owner);
        Assert.Empty(await DoneIdsAsync(owner, game, metric => metric == "steam"));
        Assert.Equal(saves, await DoneIdsAsync(owner, game, metric => metric is not ("hours" or "steam")));

        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);
        await SendAsync(owner, HttpMethod.Delete, "/api/steam");
        Assert.Empty(await DoneIdsAsync(owner, game, metric => metric == "steam"));
        Assert.Equal(saves, await DoneIdsAsync(owner, game, metric => metric is not ("hours" or "steam")));
    }

    [Fact]
    public async Task Failure_of_the_shared_set_does_not_stop_the_others_and_is_retried()
    {
        var (owner, _) = await SeedUsersAsync();
        int serverError = NewApp(), malformed = NewApp(), empty = NewApp(), badRarity = NewApp(), surrogate = NewApp(), good = NewApp();
        int[] all = [serverError, malformed, empty, badRarity, surrogate, good];
        foreach (var app in all)
        {
            _steam.Achievements[app] = [new("a", 60)];
            Unlock(app, ("a", Unlocked));
        }

        _steam.Override = (uri, _) => Task.FromResult(
            Is(uri, "GetSchemaForGame", serverError) ? Raw("{}", HttpStatusCode.InternalServerError)
            : Is(uri, "GetSchemaForGame", malformed) ? Raw("<html>busy</html>")
            : Is(uri, "GetSchemaForGame", empty) ? Raw("{}")
            : Is(uri, "GetGlobalAchievementPercentages", badRarity) ? Raw("""{"achievementpercentages":{"achievements":[{""")
            : Is(uri, "GetSchemaForGame", surrogate)
                ? Raw("""{"game":{"availableGameStats":{"achievements":[{"name":"a","displayName":"half \ud83d","hidden":0}]}}}""")
            : null);
        await LinkAsync(owner);
        _steam.Games = all.Select(app => (app, $"G{app}", 1L)).ToList();
        await ReadAsync(await ImportAsync(owner, all));

        await ReadAchievementsAsync(owner);

        Assert.Equal(150, await XpAsync(owner));
        _steam.Override = null;
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAchievementsAsync(owner);
        Assert.Equal(50 * all.Length + 600, await XpAsync(owner));
    }

    [Fact]
    public async Task Broken_player_answers_and_timeouts_keep_what_there_was()
    {
        var (owner, _) = await SeedUsersAsync();
        int slow = NewApp(), malformed = NewApp(), noSuccess = NewApp(), html = NewApp(), nulls = NewApp();
        int[] all = [slow, malformed, noSuccess, html, nulls];
        foreach (var app in all)
        {
            _steam.Achievements[app] = [new("a", 60), new("b", 60)];
            Unlock(app, ("a", Unlocked));
        }

        await LinkAsync(owner);
        _steam.Games = all.Select(app => (app, $"G{app}", 1L)).ToList();
        await ReadAsync(await ImportAsync(owner, all));
        await ReadAchievementsAsync(owner);
        Assert.Equal(50 * all.Length, await XpAsync(owner));

        _steam.Override = async (uri, token) =>
        {
            if (Is(uri, "GetPlayerAchievements", slow))
            {
                await Task.Delay(Timeout.Infinite, token);
            }

            return Is(uri, "GetPlayerAchievements", malformed) ? Raw("""{"playerstats":{"achievements":[""")
                : Is(uri, "GetPlayerAchievements", noSuccess) ? Raw("""{"playerstats":{"success":false}}""")
                : Is(uri, "GetPlayerAchievements", html) ? Raw("<html>no</html>", HttpStatusCode.Forbidden)
                : Is(uri, "GetPlayerAchievements", nulls)
                    ? Raw("""{"playerstats":{"success":true,"achievements":[null,{},{"apiname":null,"achieved":1},{"apiname":"b","achieved":1,"unlocktime":1600000000}]}}""")
                : null;
        };
        // Read a moment ago, a refresh would not ask again.
        _clock.Offset += TimeSpan.FromMinutes(11);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);

        Assert.Equal(50 * (all.Length + 1) + 100, await XpAsync(owner));
    }

    [Fact]
    public async Task Failed_weekly_refresh_of_a_set_is_tried_again_after_an_hour()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        // Steam added one and the person earned it, but the set cannot be read this time.
        _steam.Achievements[app] = [new("a", 60), new("b", 60)];
        Unlock(app, ("a", Unlocked), ("b", Unlocked));
        _steam.Override = (uri, _) => Task.FromResult(
            Is(uri, "GetSchemaForGame", app) ? Raw("{}", HttpStatusCode.InternalServerError) : null);
        _clock.Offset += TimeSpan.FromDays(8);
        await ReadAchievementsAsync(owner);
        Assert.Equal(150, await XpAsync(owner));

        _steam.Override = null;
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAchievementsAsync(owner);

        Assert.Equal(["done", "done"], (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("state").GetString()));
    }

    [Fact]
    public async Task Failed_reading_for_an_unknown_name_is_tried_again_after_an_hour()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _steam.Achievements[app] = [new("a", 60), new("b", 60)];
        Unlock(app, ("a", Unlocked), ("b", Unlocked));
        _steam.Override = (uri, _) => Task.FromResult(
            Is(uri, "GetSchemaForGame", app) ? Raw("{}", HttpStatusCode.InternalServerError) : null);
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);
        Assert.Equal(150, await XpAsync(owner));

        _steam.Override = null;
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAchievementsAsync(owner);

        Assert.Equal(["done", "done"], (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("state").GetString()));
    }

    [Theory]
    [InlineData("another reader", 5)]
    [InlineData("unlink", 4)]
    public async Task Later_games_are_claimed_only_just_before_they_are_read(string change, int requests)
    {
        var (owner, _) = await SeedUsersAsync();
        // One more than what is asked at a time.
        var apps = Enumerable.Range(0, 5).Select(_ => NewApp()).ToArray();
        foreach (var app in apps)
        {
            _steam.Achievements[app] = [new("a", 60)];
        }

        await LinkAsync(owner);
        _steam.Games = apps.Select(app => (app, $"G{app}", 1L)).ToList();
        await ReadAsync(await ImportAsync(owner, apps));
        _steam.BeforePlayerAnswer = async () =>
        {
            _steam.BeforePlayerAnswer = null;
            if (change == "unlink")
            {
                await SendAsync(owner, HttpMethod.Delete, "/api/steam");
            }
            else
            {
                await ReadAchievementsAsync(owner);
            }
        };

        await ReadAchievementsAsync(owner);

        Assert.Equal(requests, apps.Sum(app => _steam.Count("GetPlayerAchievements", app)));
    }

    [Fact]
    public async Task Person_is_not_asked_about_before_every_set_of_the_group_is_read()
    {
        var (owner, _) = await SeedUsersAsync();
        int first = NewApp(), second = NewApp();
        _steam.Achievements[first] = [new("a", 60)];
        _steam.Achievements[second] = [new("a", 60)];
        await LinkAsync(owner);
        _steam.Games = [(first, $"G{first}", 1), (second, $"G{second}", 1)];
        await ReadAsync(await ImportAsync(owner, first, second));
        // Not a Steam failure, so the reading of this person stops.
        _steam.Override = (uri, _) => Is(uri, "GetSchemaForGame", second)
            ? Task.FromException<HttpResponseMessage?>(new NotSupportedException())
            : Task.FromResult<HttpResponseMessage?>(null);

        await Assert.ThrowsAsync<NotSupportedException>(() => ReadAchievementsAsync(owner));

        Assert.Equal(0, _steam.Count("GetPlayerAchievements", first));
    }

    [Fact]
    public async Task Set_without_any_percentage_is_not_stored_and_is_tried_again_after_an_hour()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", null), new("b", null)];
        Unlock(app, ("a", Unlocked));
        await LinkedGameAsync(owner, app);

        await ReadAchievementsAsync(owner);

        await using (var context = CreateContext())
        {
            Assert.False(await context.SteamGames.AnyAsync(game => game.AppId == app, Token));
        }

        _steam.Achievements[app] = [new("a", 60), new("b", null)];
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAchievementsAsync(owner);
        Assert.Equal(150, await XpAsync(owner));
    }

    [Fact]
    public async Task Text_that_cannot_be_read_fails_only_that_game()
    {
        var (owner, _) = await SeedUsersAsync();
        int broken = NewApp(), good = NewApp();
        foreach (var app in new[] { broken, good })
        {
            _steam.Achievements[app] = [new("a", 60)];
            Unlock(app, ("a", Unlocked));
        }

        _steam.Override = (uri, _) => Task.FromResult(Is(uri, "GetGlobalAchievementPercentages", broken)
            ? Raw("""{"achievementpercentages":{"achievements":[{"name":"a","percent":"\ud83d"}]}}""")
            : null);
        await LinkAsync(owner);
        _steam.Games = [(broken, $"G{broken}", 1), (good, $"G{good}", 1)];
        await ReadAsync(await ImportAsync(owner, broken, good));

        await ReadAchievementsAsync(owner);

        Assert.Equal(150, await XpAsync(owner));
    }

    [Fact]
    public async Task Worker_goes_on_without_waiting_after_a_full_round()
    {
        var (owner, _) = await SeedUsersAsync();
        // One more than a round has.
        var apps = Enumerable.Range(0, 101).Select(_ => NewApp()).ToArray();
        await LinkAsync(owner);
        _steam.Games = apps.Select(app => (app, $"G{app}", 1L)).ToList();
        foreach (var group in apps.Chunk(100))
        {
            await ReadAsync(await ImportAsync(owner, group));
        }

        using var worker = new SteamAchievementsWorker(
            Services.GetRequiredService<IServiceScopeFactory>(), new SteamAchievementsSignal(),
            Services.GetRequiredService<IOptions<SteamOptions>>(), NullLogger<SteamAchievementsWorker>.Instance);
        await worker.StartAsync(Token);
        var pending = apps.Length;
        for (var attempt = 0; attempt < 200 && pending > 0; attempt++)
        {
            await Task.Delay(100, Token);
            pending = (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32();
        }

        await worker.StopAsync(Token);
        Assert.Equal(0, pending);
    }

    [Fact]
    public async Task Strange_texts_names_icons_and_percentages_are_cleaned()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        var hash = new string('a', 40);
        var longName = new string('x', 255) + "\U0001F600";
        object Item(string name, string? display, string? description = null, string? icon = null) =>
            new { name, displayName = display, hidden = 0, description, icon, icongray = icon };
        string Schema(params object?[] items) => JsonSerializer.Serialize(new { game = new { availableGameStats = new { achievements = items } } });
        var portuguese = Schema(
            null,
            new { hidden = 0 },
            Item("long", longName, new string('d', 5000), $"https://evil.example/x/{hash}.jpg"),
            Item("nul", "be\0fore", "\0", "javascript:alert(1)"),
            Item("nul", "duplicate"),
            Item("ba\0d", "bad name"),
            Item(new string('n', 129), "name too long"),
            Item("bare", null, null, $"https://evil.example/{hash}.jpg?next=1"),
            Item("onlypt", "so em portugues", "descricao"),
            Item("negative", "n"), Item("over", "o"), Item("nan", "n"), Item("object", "o"));
        var english = Schema(Item("long", "Long", null, null), Item("onlyen", "only english", ""));
        var rarity = """
            {"achievementpercentages":{"achievements":[null,{},{"name":"long","percent":"60"},{"name":"nul","percent":60},
            {"name":"bare","percent":"60"},{"name":"onlypt","percent":"60"},{"name":"onlyen","percent":"60"},{"name":"negative","percent":"-1"},
            {"name":"over","percent":101},{"name":"nan","percent":"NaN"},{"name":"object","percent":{}}]}}
            """;
        _steam.Override = (uri, _) => Task.FromResult(
            Is(uri, "GetSchemaForGame", app) ? Raw(uri.Query.Contains("portuguese") ? portuguese : english)
            : Is(uri, "GetGlobalAchievementPercentages", app) ? Raw(rarity)
            : null);
        var game = await LinkedGameAsync(owner, app);

        await ReadAchievementsAsync(owner);

        var items = (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("steam"))
            .ToDictionary(item => item.GetProperty("name").GetProperty("en").GetString()!);
        Assert.Equal(["Long", "bare", "before", "only english", "so em portugues"], items.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new string('x', 255), items["Long"].GetProperty("name").GetProperty("pt").GetString());
        Assert.Equal(1024, items["Long"].GetProperty("description").GetProperty("en").GetString()!.Length);
        Assert.Equal(
            $"https://shared.akamai.steamstatic.com/community_assets/images/apps/{app}/{hash}.jpg",
            items["Long"].GetProperty("iconUrl").GetString());
        Assert.All(new[] { items["before"], items["bare"] }, item => Assert.Equal(JsonValueKind.Null, item.GetProperty("iconUrl").ValueKind));
        Assert.Equal(JsonValueKind.Null, items["before"].GetProperty("description").ValueKind);
        Assert.Equal("descricao", items["so em portugues"].GetProperty("description").GetProperty("en").GetString());
        Assert.Equal("only english", items["only english"].GetProperty("name").GetProperty("pt").GetString());
    }

    [Fact]
    public async Task Huge_list_is_cut_and_stored()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = Enumerable.Range(0, 6000).Select(index => new StubAchievement($"a{index}", 60)).ToList();
        Unlock(app, Enumerable.Range(0, 6000).Select(index => ($"a{index}", Unlocked)).ToArray());
        var game = await LinkedGameAsync(owner, app);

        await ReadAchievementsAsync(owner);

        Assert.Equal(5000, (await SteamItemsAsync(owner, game)).Count);
        Assert.Equal(5000 * 50 + 100, await XpAsync(owner));
    }

    [Theory]
    [InlineData("unlink")]
    [InlineData("remove")]
    [InlineData("choose")]
    public async Task Change_while_steam_answers_stores_nothing_of_the_old_game(string change)
    {
        var (owner, _) = await SeedUsersAsync();
        int app = NewApp(), next = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        _steam.Achievements[next] = [new("a", 1)];
        Unlock(app, ("a", Unlocked));
        Unlock(next, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        _steam.Games = [(app, $"G{app}", 30), (next, $"G{next}", 30)];
        _steam.BeforePlayerAnswer = async () =>
        {
            _steam.BeforePlayerAnswer = null;
            var response = change switch
            {
                "unlink" => await SendAsync(owner, HttpMethod.Delete, "/api/steam"),
                "remove" => await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}"),
                _ => await ChooseGameAsync(owner, game, next),
            };
            Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        };

        await ReadAchievementsAsync(owner);

        Assert.Equal(0, await XpAsync(owner));
        if (change == "choose")
        {
            Assert.Equal(1, (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32());
            await ReadAchievementsAsync(owner);
            Assert.Equal(1300, await XpAsync(owner));
        }
    }

    [Fact]
    public async Task Asked_again_during_a_reading_stays_due()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        _steam.BeforePlayerAnswer = async () =>
        {
            _steam.BeforePlayerAnswer = null;
            // A reading that takes long. Before 10 minutes the refresh would leave the game to it.
            _clock.Offset += TimeSpan.FromMinutes(11);
            await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        };

        await ReadAchievementsAsync(owner);

        Assert.Equal(1, (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32());
        await ReadAchievementsAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
        // Asked by the person, so unchanged hours do not matter.
        _clock.Offset += TimeSpan.FromMinutes(11);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);
        Assert.Equal(3, _steam.Count("GetPlayerAchievements", app));
    }

    [Fact]
    public async Task Two_users_reading_a_new_game_at_the_same_time_create_one_set()
    {
        var (owner, other) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = Enumerable.Range(0, 200).Select(index => new StubAchievement($"a{index}", 60)).ToList();
        await LinkedGameAsync(owner, app);
        await LinkedGameAsync(other, app, OtherSteamId);
        Unlock(app, ("a0", Unlocked));
        _steam.Unlocked[(OtherSteamId, app)] = new() { ["a1"] = Unlocked };
        var waiting = 0;
        var together = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _steam.Override = async (uri, token) =>
        {
            // Both users find no set, so both ask and both try to create it.
            if (Is(uri, "GetSchemaForGame", app))
            {
                if (Interlocked.Increment(ref waiting) == 4)
                {
                    together.SetResult();
                }

                await together.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            }

            return null;
        };

        await Task.WhenAll(ReadAchievementsAsync(owner), ReadAchievementsAsync(other)).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(4, waiting);
        Assert.Equal((50, 50), (await XpAsync(owner), await XpAsync(other)));
        await using var context = CreateContext();
        Assert.Equal(200, await context.GameAchievements.CountAsync(achievement => achievement.GameKey == $"steam:{app}", Token));
    }

    [Fact]
    public async Task Worker_round_reads_every_active_user_and_each_keeps_its_own()
    {
        var (owner, other) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        _steam.Unlocked[(OtherSteamId, app)] = new() { ["a"] = Unlocked };
        await LinkedGameAsync(owner, app);
        await LinkedGameAsync(other, app, OtherSteamId);
        await SetActiveAsync(other, false);

        await ReadRoundAsync();
        await ReadAchievementsAsync(other);

        Assert.Equal(1, _steam.Count("GetPlayerAchievements", app));
        Assert.Equal(150, await XpAsync(owner));
        await SetActiveAsync(other, true);
        await ReadRoundAsync();
        Assert.Equal(150, await XpAsync(other));

        await SendAsync(owner, HttpMethod.Delete, "/api/steam");
        Assert.Equal((0, 150), (await XpAsync(owner), await XpAsync(other)));
    }

    [Fact]
    public async Task No_endpoint_gives_the_texts_of_a_hidden_one_that_is_not_earned()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("zzsecret", 60, IsHidden: true), new("open", 60)];
        Unlock(app, ("open", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        await UploadMinecraftAsync(owner, game);

        string[] addresses =
        [
            "/api/library", $"/api/library/{game}", $"/api/library/{game}/achievements", "/api/library/achievements/recent",
            "/api/library/achievements/general", "/api/library/progress", "/api/library/medals", "/api/steam", "/api/steam/games",
            $"/api/library/{game}/saves",
        ];
        foreach (var address in addresses)
        {
            var response = await SendAsync(owner, HttpMethod.Get, address);
            Assert.True(response.IsSuccessStatusCode, address);
            var body = await response.Content.ReadAsStringAsync(Token);
            Assert.DoesNotContain("zzsecret", body);
            Assert.DoesNotContain(StubSteamHandler.IconOf("zzsecret"), body);
            Assert.DoesNotContain(StubSteamHandler.IconOf("zzsecret", gray: true), body);
        }
    }

    [Fact]
    public async Task Migration_goes_down_and_up_with_data()
    {
        await using var shared = CreateContext();
        var address = new NpgsqlConnectionStringBuilder(shared.Database.GetConnectionString()) { Database = "steam_migration" };
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(address.ConnectionString).Options);
        await context.Database.MigrateAsync(Token);
        var user = CreateUser("migration@example.test", "Migration");
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);
        var now = DateTime.UtcNow;
        LibraryEntry Entry(string title, int? app) => new()
        {
            UserId = user.Id, Title = title, SteamAppId = app, CreatedAt = now, UpdatedAt = now,
        };
        var linked = Entry("Linked", 1);
        var alone = Entry("Alone", null);
        var hours = new GameAchievement { GameKey = "title:x", Metric = "hours", Tier = 1, Target = 1, Difficulty = AchievementDifficulty.Easy };
        var steam = new GameAchievement { GameKey = "steam:1", Metric = "steam", Tier = 1, Target = 1, Difficulty = AchievementDifficulty.Epic };
        context.AddRange(linked, alone, new SteamAchievement
        {
            AppId = 1, ApiName = "a", NamePt = "a", NameEn = "a", GameAchievement = steam,
        }, new SteamGameReading { AppId = 1, AchievementsReadAt = now });
        context.EarnedAchievements.AddRange(
            new EarnedAchievement { LibraryEntry = linked, GameAchievement = steam, EarnedAt = now },
            new EarnedAchievement { LibraryEntry = linked, GameAchievement = hours, EarnedAt = now });
        await context.SaveChangesAsync(Token);
        context.ChangeTracker.Clear();
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync("20261222092608_AddCatalogTraits", Token);
        Assert.Equal("hours", (await context.GameAchievements.AsNoTracking().SingleAsync(Token)).Metric);
        Assert.Equal(1, await context.EarnedAchievements.CountAsync(Token));

        await migrator.MigrateAsync(cancellationToken: Token);
        var entries = await context.LibraryEntries.AsNoTracking().ToDictionaryAsync(entry => entry.Title, Token);
        Assert.NotNull(entries["Linked"].SteamAchievementsDueAt);
        Assert.Null(entries["Alone"].SteamAchievementsDueAt);
        Assert.Equal(0, await context.SteamGames.CountAsync(Token));
        await context.Database.EnsureDeletedAsync(Token);
    }

    private static bool Is(Uri uri, string method, int app) =>
        uri.AbsolutePath.Contains(method) && uri.Query.TrimStart('?').Split('&').Any(part => part == $"appid={app}" || part == $"gameid={app}");

    private static HttpResponseMessage Raw(string content, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private async Task UploadMinecraftAsync(User user, int game)
    {
        using var content = new MultipartFormDataContent { { new ByteArrayContent(Saves.SaveSamples.Minecraft), "file", "stats.json" } };
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = content;
        await ReadAsync(await Client.SendAsync(request, Token));
    }

    private async Task<List<int>> DoneIdsAsync(User user, int game, Func<string, bool> metric) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("state").GetString() == "done" && metric(item.GetProperty("metric").GetString()!))
            .Select(item => item.GetProperty("id").GetInt32()).ToList();

    private async Task ReadRoundAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadDueAsync(Token);
    }

    private async Task SetActiveAsync(User user, bool active)
    {
        await using var context = CreateContext();
        await context.Users.Where(candidate => candidate.Id == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.isActive, active), Token);
    }
}
