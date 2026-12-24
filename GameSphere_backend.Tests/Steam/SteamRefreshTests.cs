#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

// What a manual refresh asks again, and what happens when the account changes while Steam answers.
public sealed partial class SteamTests
{
    [Fact]
    public async Task Refresh_does_not_ask_again_for_a_game_read_less_than_ten_minutes_ago()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _clock.Offset += TimeSpan.FromMinutes(9);
        await SyncAndReadAsync(owner);
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", app));

        _clock.Offset += TimeSpan.FromMinutes(2);
        await SyncAndReadAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
    }

    [Fact]
    public async Task Refresh_does_not_ask_again_for_a_game_that_failed_less_than_ten_minutes_ago()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        _steam.PlayerFailures[app] = (HttpStatusCode.InternalServerError, "nope");
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _clock.Offset += TimeSpan.FromMinutes(9);
        await SyncAndReadAsync(owner);
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", app));

        _clock.Offset += TimeSpan.FromMinutes(2);
        await SyncAndReadAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
    }

    [Fact]
    public async Task Changed_hours_are_read_again_at_once()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _steam.Games = [(app, $"G{app}", 90)];
        await SyncAndReadAsync(owner);

        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
    }

    [Theory]
    [InlineData(30, 0)]
    [InlineData(90, 1)]
    public async Task Refresh_during_a_reading_marks_only_changed_hours(int minutes, int pending)
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        _steam.BeforePlayerAnswer = async () =>
        {
            _steam.BeforePlayerAnswer = null;
            _steam.Games = [(app, $"G{app}", minutes)];
            await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        };

        await ReadAchievementsAsync(owner);

        Assert.Equal(pending, (await StatusAsync(owner)).GetProperty("pendingGames").GetInt32());
    }

    [Fact]
    public async Task Refresh_waits_ten_minutes_for_a_linked_game_that_steam_no_longer_lists()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        _steam.Games = [];

        await SyncAndReadAsync(owner);
        Assert.Equal(1, _steam.Count("GetPlayerAchievements", app));

        _clock.Offset += TimeSpan.FromMinutes(11);
        await SyncAndReadAsync(owner);
        Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
    }

    [Theory]
    [InlineData("choose", "unlink")]
    [InlineData("choose", "relink")]
    [InlineData("sync", "unlink")]
    [InlineData("sync", "relink")]
    [InlineData("import", "unlink")]
    [InlineData("import", "relink")]
    public async Task Account_changed_while_steam_lists_the_games_stores_nothing(string action, string change)
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        var game = await CreateGameAsync(owner, $"G{app}");
        _steam.Games = [(app, $"G{app}", 30), (app + 1_000_000, $"New {app}", 30)];
        await LinkAsync(owner);
        _steam.Override = async (uri, _) =>
        {
            if (!uri.AbsolutePath.Contains("GetOwnedGames"))
            {
                return null;
            }

            _steam.Override = null;
            var response = change == "unlink"
                ? await SendAsync(owner, HttpMethod.Delete, "/api/steam")
                : await ConfirmAsync(owner, Answer(await StartAsync(owner), OtherSteamId));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            return null;
        };

        var answer = action switch
        {
            "choose" => await ChooseGameAsync(owner, game, app),
            "sync" => await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"),
            _ => await ImportAsync(owner, app + 1_000_000),
        };

        await AssertProblemAsync(answer, HttpStatusCode.Conflict, "steam_not_linked");
        AssertPlayTime(await GameAsync(owner, game), null, null);
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.SingleAsync(item => item.UserId == owner.Id, Token);
        Assert.Null(entry.SteamAppId);
        Assert.False(await context.SteamAccounts.AnyAsync(account => account.UserId == owner.Id && account.SyncedAt != null, Token));
    }

    [Theory]
    [InlineData(7 * 24 * 60 * 60, 599, true)]
    [InlineData(7 * 24 * 60 * 60, 600, false)]
    [InlineData(60 * 60, 599, true)]
    [InlineData(60 * 60, 600, false)]
    public void Recent_means_less_than_ten_minutes_after_a_success_or_a_failure(int wait, int age, bool recent)
    {
        var read = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var now = read.AddSeconds(age);

        Assert.Equal(recent, SteamAchievementReader.IsRecent(read.AddSeconds(wait), now));
        Assert.False(SteamAchievementReader.IsRecent(null, now));
    }

    private const int Minute = 60;

    /// <summary>Criterion 117: after playing, it is read now or 10 minutes after the last reading.</summary>
    [Theory]
    [InlineData(7 * 24 * 60 * Minute, 10 * Minute)]
    [InlineData((7 * 24 * 60 - 4) * Minute, 6 * Minute)]
    [InlineData((7 * 24 * 60 - 10) * Minute, 0)]
    [InlineData(3 * 24 * 60 * Minute, 0)]
    // Being read right now, or tried without success.
    [InlineData(60 * Minute, 10 * Minute)]
    [InlineData(57 * Minute, 7 * Minute)]
    [InlineData(50 * Minute, 0)]
    // Already waiting for the 10 minutes.
    [InlineData(10 * Minute, 10 * Minute)]
    [InlineData(3 * Minute, 3 * Minute)]
    [InlineData(-Minute, 0)]
    public void After_playing_it_is_read_soon_without_asking_twice(int due, int expected)
    {
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddSeconds(expected), SteamAchievementReader.AfterPlaying(now.AddSeconds(due), now));
        Assert.Equal(now, SteamAchievementReader.AfterPlaying(null, now));
    }

    // Accepted limit: a weekly reading due in 50 to 60 minutes looks like a recent failure.
    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    public async Task Game_due_within_the_hour_waits_for_the_automatic_reading_unless_its_hours_changed(int minutes)
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);

        _clock.Offset += TimeSpan.FromDays(7) - TimeSpan.FromMinutes(55);
        _steam.Games = [(app, $"G{app}", minutes)];
        await SyncAndReadAsync(owner);
        var hasChanged = minutes != 30;
        Assert.Equal(hasChanged ? 2 : 1, _steam.Count("GetPlayerAchievements", app));

        if (!hasChanged)
        {
            _clock.Offset += TimeSpan.FromMinutes(56);
            await ReadAchievementsAsync(owner);
            Assert.Equal(2, _steam.Count("GetPlayerAchievements", app));
        }
    }

    [Theory]
    [InlineData("choose")]
    [InlineData("sync")]
    [InlineData("import")]
    public async Task Same_account_linked_again_while_steam_lists_the_games_is_not_a_change(string action)
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        var game = await CreateGameAsync(owner, $"G{app}");
        _steam.Games = [(app, $"G{app}", 30), (app + 1_000_000, $"New {app}", 30)];
        await LinkAsync(owner);
        string? steamId;
        await using (var before = CreateContext())
        {
            steamId = (await before.SteamAccounts.SingleAsync(account => account.UserId == owner.Id, Token)).SteamId;
        }

        _steam.Override = async (uri, _) =>
        {
            if (!uri.AbsolutePath.Contains("GetOwnedGames"))
            {
                return null;
            }

            _steam.Override = null;
            var response = await ConfirmAsync(owner, Answer(await StartAsync(owner), steamId));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            return null;
        };

        var answer = action switch
        {
            "choose" => await ChooseGameAsync(owner, game, app),
            "sync" => await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"),
            _ => await ImportAsync(owner, app + 1_000_000),
        };

        Assert.True(answer.IsSuccessStatusCode, answer.StatusCode.ToString());
        await using var context = CreateContext();
        var linked = await context.LibraryEntries.Where(item => item.UserId == owner.Id && item.SteamAppId != null)
            .Select(item => item.SteamAppId).ToListAsync(Token);
        Assert.Equal([action == "import" ? app + 1_000_000 : app], linked);
    }

    private async Task SyncAndReadAsync(User user)
    {
        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
        await ReadAchievementsAsync(user);
    }
}
