#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

// The official achievements of Steam. The reader is called directly, so the worker is taken out.
public sealed partial class SteamTests
{
    private const string OtherSteamId = "76561197960287999";
    private const long Unlocked = 1_600_000_000;
    private static int _lastAppId = 5_000_000;
    private readonly FakeClock _clock = new();
    private readonly CapturingLogs _logs = new();

    private static int NewApp() => System.Threading.Interlocked.Increment(ref _lastAppId);

    private void ConfigureAchievementServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddLogging(logging => logging.AddProvider(_logs));
    }

    [Fact]
    public async Task Rarity_gives_the_difficulty_and_earned_ones_enter_with_their_date()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] =
        [
            new("a", 50), new("b", 49.9), new("c", 20), new("d", 19.9), new("e", 5), new("f", 4.9), new("g", null),
        ];
        Unlock(app, ("a", Unlocked), ("c", 0), ("e", -5), ("f", 99_999_999_999));
        var game = await LinkedGameAsync(owner, app);

        await ReadAchievementsAsync(owner);

        var items = await SteamItemsAsync(owner, game);
        Assert.Equal(["easy", "medium", "medium", "hard", "hard", "epic"], items.Select(item => item.GetProperty("difficulty").GetString()));
        Assert.Equal([1, 2, 3, 4, 5, 6], items.Select(item => item.GetProperty("tier").GetInt32()));
        Assert.Equal(["done", "locked", "done", "locked", "done", "done"], items.Select(item => item.GetProperty("state").GetString()));
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(Unlocked), items[0].GetProperty("earnedAt").GetDateTime().ToUniversalTime());
        Assert.All(new[] { items[2], items[4], items[5] }, item =>
            Assert.InRange(item.GetProperty("earnedAt").GetDateTime().ToUniversalTime(), DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow));
        var first = items[0].GetProperty("steam");
        Assert.Equal("a portuguese", first.GetProperty("name").GetProperty("pt").GetString());
        Assert.Equal("About a english", first.GetProperty("description").GetProperty("en").GetString());
        Assert.Equal(
            $"https://shared.akamai.steamstatic.com/community_assets/images/apps/{app}/{StubSteamHandler.IconOf("a")}.jpg",
            first.GetProperty("iconUrl").GetString());
        Assert.EndsWith(StubSteamHandler.IconOf("b", gray: true) + ".jpg", items[1].GetProperty("steam").GetProperty("iconUrl").GetString());
        Assert.Equal(49.9, items[1].GetProperty("steam").GetProperty("percent").GetDouble());
        Assert.Equal(1000, await XpAsync(owner));

        var card = (await GameAsync(owner, game)).GetProperty("progress");
        var all = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("total").GetInt32();
        Assert.Equal((4, all), (card.GetProperty("completed").GetInt32(), card.GetProperty("total").GetInt32()));
        var recent = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/achievements/recent"))).EnumerateArray().ToList();
        Assert.Equal(4, recent.Count);
        Assert.All(recent, item => Assert.Equal(JsonValueKind.Object, item.GetProperty("achievement").GetProperty("steam").ValueKind));
        var medals = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/medals"))).EnumerateArray();
        Assert.Contains(medals, medal => medal.GetProperty("value").GetInt32() == 4);
    }

    [Fact]
    public async Task Hidden_text_is_never_answered_until_it_is_earned()
    {
        var (owner, other) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("secret", 60, IsHidden: true)];
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        var hidden = Assert.Single(await SteamItemsAsync(owner, game)).GetProperty("steam");
        Assert.True(hidden.GetProperty("isHidden").GetBoolean());
        Assert.All(new[] { "name", "description", "iconUrl" }, name => Assert.Equal(JsonValueKind.Null, hidden.GetProperty(name).ValueKind));

        Unlock(app, ("secret", Unlocked));
        _clock.Offset += TimeSpan.FromDays(8);
        await ReadAchievementsAsync(owner);

        var shown = Assert.Single(await SteamItemsAsync(owner, game)).GetProperty("steam");
        Assert.Equal("secret english", shown.GetProperty("name").GetProperty("en").GetString());
        var foreign = await LinkedGameAsync(other, app, OtherSteamId);
        await ReadAchievementsAsync(other);
        Assert.Equal(JsonValueKind.Null, Assert.Single(await SteamItemsAsync(other, foreign)).GetProperty("steam").GetProperty("name").ValueKind);
    }

    [Fact]
    public async Task Failing_game_does_not_stop_the_others_and_waits_an_hour()
    {
        var (owner, _) = await SeedUsersAsync();
        int broken = NewApp(), good = NewApp(), noStats = NewApp(), denied = NewApp();
        foreach (var app in new[] { broken, good, noStats, denied })
        {
            _steam.Achievements[app] = [new("a", 60)];
            Unlock(app, ("a", Unlocked));
        }

        _steam.PlayerFailures[broken] = (HttpStatusCode.InternalServerError, "nope");
        _steam.PlayerFailures[noStats] = (HttpStatusCode.BadRequest, """{"playerstats":{"error":"Requested app has no stats","success":false}}""");
        _steam.PlayerFailures[denied] = (HttpStatusCode.Forbidden, "{}");
        await LinkAsync(owner);
        _steam.Games = [(broken, $"G{broken}", 1), (good, $"G{good}", 1), (noStats, $"G{noStats}", 1), (denied, $"G{denied}", 1)];
        await ReadAsync(await ImportAsync(owner, broken, good, noStats, denied));

        await ReadAchievementsAsync(owner);
        await ReadAchievementsAsync(owner);

        Assert.Equal(150, await XpAsync(owner));
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", broken));
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", noStats));
        _clock.Offset += TimeSpan.FromMinutes(61);
        await ReadAchievementsAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", broken));
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", denied));
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", good));
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", noStats));
    }

    [Fact]
    public async Task Private_profile_keeps_everything_and_running_twice_changes_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _steam.IsPrivate = true;
        _clock.Offset += TimeSpan.FromDays(8);
        await ReadAchievementsAsync(owner);
        _steam.IsPrivate = false;
        _steam.Unlocked.Clear();
        _clock.Offset += TimeSpan.FromHours(2);
        await ReadAchievementsAsync(owner);

        Assert.Equal("done", Assert.Single(await SteamItemsAsync(owner, game)).GetProperty("state").GetString());
        Assert.Equal(150, await XpAsync(owner));
    }

    [Fact]
    public async Task Game_without_achievements_is_asked_once()
    {
        var (owner, other) = await SeedUsersAsync();
        var app = NewApp();
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        await LinkedGameAsync(other, app, OtherSteamId);
        await ReadAchievementsAsync(other);

        Assert.Equal(2, _steam.Count("GetSchemaForGame", app));
        Assert.Equal(0, _steam.Count("GetPlayerAchievements", app));
        Assert.Equal(0, (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32());
    }

    [Fact]
    public async Task New_achievements_are_added_and_difficulty_stays()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60), new("late", null)];
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        var before = Assert.Single(await SteamItemsAsync(owner, game));

        _steam.Achievements[app] = [new("new", 1), new("a", 2), new("late", 30)];
        Unlock(app, ("new", Unlocked));
        _clock.Offset += TimeSpan.FromDays(8);
        await ReadAchievementsAsync(owner);

        var items = await SteamItemsAsync(owner, game);
        Assert.Equal(["a english", "new english", "late english"], items.Select(item => item.GetProperty("steam").GetProperty("name").GetProperty("en").GetString()));
        Assert.Equal(["easy", "legendary", "medium"], items.Select(item => item.GetProperty("difficulty").GetString()));
        Assert.Equal(before.GetProperty("id").GetInt32(), items[0].GetProperty("id").GetInt32());
        Assert.Equal(2, items[0].GetProperty("steam").GetProperty("percent").GetDouble());
        Assert.Equal("done", items[1].GetProperty("state").GetString());
    }

    [Fact]
    public async Task Unknown_unlocked_name_reads_the_set_again_after_an_hour()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        _steam.Achievements[app] = [new("a", 60), new("b", 60)];
        Unlock(app, ("b", Unlocked));
        _clock.Offset += TimeSpan.FromHours(2);

        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);

        Assert.Equal(["locked", "done"], (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("state").GetString()));
    }

    [Fact]
    public async Task Unchanged_hours_do_not_ask_steam_again()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        Assert.Equal(1, (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32());
        await ReadAchievementsAsync(owner);

        _clock.Offset += TimeSpan.FromHours(13);
        await UpdateOldAsync();
        await ReadAchievementsAsync(owner);
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", app));

        _steam.Games = [(app, $"G{app}", 90)];
        _clock.Offset += TimeSpan.FromHours(13);
        await UpdateOldAsync();
        await ReadAchievementsAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
    }

    [Fact]
    public async Task Unlinking_linking_again_and_choosing_another_game_remove_them()
    {
        var (owner, _) = await SeedUsersAsync();
        int first = NewApp(), second = NewApp();
        _steam.Achievements[first] = [new("a", 60)];
        _steam.Achievements[second] = [new("a", 1)];
        Unlock(first, ("a", Unlocked));
        Unlock(second, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, first);
        await ReadAchievementsAsync(owner);
        Assert.Equal(150, await XpAsync(owner));

        _steam.Games = [(first, $"G{first}", 1), (second, $"G{second}", 1)];
        await ReadAsync(await ChooseGameAsync(owner, game, second));
        Assert.Equal(0, await XpAsync(owner));
        await ReadAchievementsAsync(owner);
        Assert.Equal(1300, await XpAsync(owner));

        await LinkAsync(owner);
        Assert.Equal(0, await XpAsync(owner));
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(owner);
        await SendAsync(owner, HttpMethod.Delete, "/api/steam");
        Assert.Equal(0, await XpAsync(owner));
        await using var context = CreateContext();
        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == owner.Id && entry.SteamAchievementsDueAt != null, Token));
    }

    [Fact]
    public async Task Repeated_game_counts_once_and_is_read_once()
    {
        var (owner, other) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        var copy = await CreateGameAsync(owner, $"Copy {app}");
        await ReadAsync(await ChooseGameAsync(owner, copy, app));
        var foreign = await LinkedGameAsync(other, app, OtherSteamId);

        await ReadAchievementsAsync(owner);
        await ReadAchievementsAsync(other);

        Assert.Equal(1 + 1, _steam.Count("GetPlayerAchievements", app));
        Assert.Equal(2, _steam.Count("GetSchemaForGame", app));
        Assert.Equal(150, await XpAsync(owner));
        Assert.Equal(0, await XpAsync(other));
        Assert.Equal("done", Assert.Single(await SteamItemsAsync(owner, copy)).GetProperty("state").GetString());
        Assert.Equal("locked", Assert.Single(await SteamItemsAsync(other, foreign)).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Get, $"/api/library/{game}/achievements")).StatusCode);
    }

    [Fact]
    public async Task Account_changed_while_steam_answers_gets_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        await LinkedGameAsync(owner, app);
        _steam.BeforePlayerAnswer = async () =>
        {
            await using var context = CreateContext();
            await context.SteamAccounts.Where(account => account.UserId == owner.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(account => account.SteamId, OtherSteamId), Token);
        };

        await ReadAchievementsAsync(owner);

        Assert.Equal(0, await XpAsync(owner));
    }

    [Fact]
    public async Task Save_reread_keeps_the_steam_ones()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        using (var content = new MultipartFormDataContent { { new ByteArrayContent(Saves.SaveSamples.Minecraft), "file", "stats.json" } })
        {
            using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", owner);
            request.Content = content;
            await ReadAsync(await Client.SendAsync(request, Token));
        }

        // As if the save had been read as another game before this one had its own reader.
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.GameKey, "title:old"), Token);
            await context.SaveFiles.Where(save => save.LibraryEntryId == game).ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);
        }

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
        }

        Assert.Equal("done", Assert.Single(await SteamItemsAsync(owner, game)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Key_and_identifier_stay_out_of_addresses_and_logs()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        _steam.PlayerFailures[app] = (HttpStatusCode.InternalServerError, "nope");

        await ReadAchievementsAsync(owner);

        var sent = _steam.Requests.Where(request => request.Uri.AbsolutePath.Contains("ISteamUserStats")).ToList();
        Assert.Equal(4, sent.Count);
        Assert.All(sent, request => Assert.Equal(("api.steampowered.com", "test-key"), (request.Uri.Host, request.Key)));
        Assert.All(_steam.Requests, request => Assert.DoesNotContain("test-key", request.Uri.ToString()));
        Assert.NotEmpty(_logs.Messages);
        Assert.DoesNotContain(_logs.Messages, message => message.Contains("test-key") || message.Contains(SteamId));
    }

    private void Unlock(int app, params (string Name, long At)[] achievements) =>
        _steam.Unlocked[(SteamId, app)] = achievements.ToDictionary(item => item.Name, item => item.At);

    /// <summary>A game of the library linked to a Steam game, waiting to be read.</summary>
    private async Task<int> LinkedGameAsync(User user, int app, string steamId = SteamId)
    {
        var address = await StartAsync(user);
        Assert.Equal(HttpStatusCode.NoContent, (await ConfirmAsync(user, Answer(address, steamId))).StatusCode);
        var game = await CreateGameAsync(user, $"G{app}");
        _steam.Games = [(app, $"G{app}", 30)];
        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
        return game;
    }

    private async Task ReadAchievementsAsync(User user)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadUserAsync(user.Id, Token);
    }

    private async Task<List<JsonElement>> SteamItemsAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("metric").GetString() == "steam").ToList();

    private sealed class FakeClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }

    private sealed class CapturingLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(Messages);

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                messages.Enqueue(formatter(state, exception) + exception);
        }
    }
}
