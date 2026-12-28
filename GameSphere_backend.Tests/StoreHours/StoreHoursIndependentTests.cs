#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Xunit;

namespace GameSphere_backend.Tests.StoreHours;

/// <summary>Cases taken from the plan of the Epic hours, written apart from the implementation.</summary>
public sealed class StoreHoursIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int AppId = 504230;
    private const string Title = "Celeste";

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    private void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    [Fact]
    public async Task A_session_open_while_the_total_arrives_counts_only_what_came_after()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-30);
        await ReportAsync(key, game, session, start, 30);
        await TotalAsync(key, game, "epic", 500);

        Wait(20);
        await ReportAsync(key, game, session, start, 50);

        var minutes = await MinutesAsync(owner, game);
        Assert.InRange(minutes, 519, 520);
        await TotalAsync(key, game, "epic", 500);
        await ReportAsync(key, game, session, start, 50);
        Assert.Equal(minutes, await MinutesAsync(owner, game));
    }

    [Fact]
    public async Task Sessions_then_total_and_total_then_old_sessions_give_the_same_hours()
    {
        var (owner, first, key) = await ArrangeAsync();
        var second = await CreateGameAsync(owner, "Second game");
        var start = Now.AddMinutes(-90);

        await ReportAsync(key, first, Guid.NewGuid(), start, 40);
        await TotalAsync(key, first, "epic", 300);
        await TotalAsync(key, second, "epic", 300);
        await ReportAsync(key, second, Guid.NewGuid(), start, 40);

        Assert.Equal(300, await MinutesAsync(owner, first));
        Assert.Equal(300, await MinutesAsync(owner, second));
    }

    [Fact]
    public async Task Totals_sessions_and_removals_at_the_same_time_never_count_twice()
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now.AddMinutes(-60);
        var session = Guid.NewGuid();

        await Task.WhenAll(
            TotalAsync(key, game, "epic", 400),
            ReportAsync(key, game, session, start, 60),
            TotalAsync(key, game, "epic", 400),
            ReportAsync(key, game, session, start, 60),
            TotalAsync(key, game, "heroic", 400));

        Assert.Equal(400, await MinutesAsync(owner, game));
        await Task.WhenAll(RemoveEpicAsync(key), RemoveEpicAsync(key), ReportAsync(key, game, session, start, 60));
        var left = await MinutesAsync(owner, game);
        // The hours of Heroic are its own and stay when they came first. They never add up with the others.
        Assert.True(left is (>= 0 and <= 60) or 400, $"{left} minutes were left.");
        await TotalAsync(key, game, "epic", 400);
        Assert.Equal(400, await MinutesAsync(owner, game));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unlinking_both_stores_in_any_order_leaves_the_sessions(bool epicFirst)
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);
        Wait(30);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        await TotalAsync(key, game, "epic", 700);

        if (epicFirst)
        {
            await RemoveEpicAsync(key);
            await UnlinkSteamAsync(owner);
        }
        else
        {
            await UnlinkSteamAsync(owner);
            await RemoveEpicAsync(key);
        }

        var playTime = await PlayTimeAsync(owner, game);
        Assert.Equal(10, playTime.GetProperty("minutes").GetInt32());
        Assert.Equal(["pc"], playTime.GetProperty("sources").EnumerateArray().Select(source => source.GetProperty("source").GetString()));
    }

    [Fact]
    public async Task Unlinking_steam_leaves_the_epic_hours_that_were_never_in_the_app()
    {
        var (owner, game, key) = await ArrangeAsync();
        await TotalAsync(key, game, "epic", 200);
        await SyncSteamAsync(owner, 100);

        await UnlinkSteamAsync(owner);

        Assert.Equal(200, await MinutesAsync(owner, game));
    }

    // Criterion 9: the hours of Epic leave; those that Steam has must still count.
    [Fact]
    public async Task Removing_epic_from_an_app_started_from_it_does_not_drop_below_steam()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 500);
        await TotalAsync(key, game, "epic", 700);
        Wait(30);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        Assert.Equal(710, await MinutesAsync(owner, game));

        await RemoveEpicAsync(key);

        var playTime = await PlayTimeAsync(owner, game);
        Assert.True(playTime.GetProperty("minutes").GetInt32() >= 500, playTime.GetRawText());
    }

    [Fact]
    public async Task Removing_epic_from_a_raised_app_does_not_drop_below_steam()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await TotalAsync(key, game, "epic", 700);
        await SyncSteamAsync(owner, 500);

        await RemoveEpicAsync(key);

        var playTime = await PlayTimeAsync(owner, game);
        Assert.True(playTime.GetProperty("minutes").GetInt32() >= 500, playTime.GetRawText());
    }

    [Fact]
    public async Task Unlinking_steam_from_an_app_that_followed_it_does_not_drop_below_epic()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 500);
        Wait(30);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        await TotalAsync(key, game, "epic", 400);

        await UnlinkSteamAsync(owner);

        var playTime = await PlayTimeAsync(owner, game);
        Assert.True(playTime.GetProperty("minutes").GetInt32() >= 400, playTime.GetRawText());
    }

    [Theory]
    [InlineData("epic")]
    [InlineData("steam")]
    public async Task After_typing_a_chosen_platform_with_sessions_changes_only_for_steam(string platform)
    {
        var (owner, game, key) = await ArrangeAsync();
        await TotalAsync(key, game, "epic", 100);
        await SyncSteamAsync(owner, 100);
        await TypeAsync(owner, game, 50);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = platform }));
        Wait(30);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        Assert.Equal(110, await MinutesAsync(owner, game));

        await TotalAsync(key, game, "epic", 900);
        Assert.Equal(110, await MinutesAsync(owner, game));
        await SyncSteamAsync(owner, 800);
        Assert.Equal(platform == "steam" ? 800 : 110, await MinutesAsync(owner, game));
    }

    [Fact]
    public async Task Level_and_hour_achievements_follow_the_total_and_come_back_down_on_removal()
    {
        var (owner, game, key) = await ArrangeAsync();
        var before = (await ProgressAsync(owner)).GetRawText();

        await TotalAsync(key, game, "epic", 60_000);
        var raised = await ProgressAsync(owner);
        Assert.True(raised.GetProperty("xp").GetInt64() > JsonDocument.Parse(before).RootElement.GetProperty("xp").GetInt64());
        Assert.True(raised.GetProperty("level").GetInt32() > 1, raised.GetRawText());
        await TotalAsync(key, game, "epic", 60_000);
        Assert.Equal(raised.GetRawText(), (await ProgressAsync(owner)).GetRawText());

        await RemoveEpicAsync(key);
        Assert.Equal(before, (await ProgressAsync(owner)).GetRawText());
    }

    [Theory]
    [InlineData("""{ "store": null, "minutes": 1 }""")]
    [InlineData("""{ "store": "epic", "minutes": null }""")]
    [InlineData("""{ "store": "steam", "minutes": 1 }""")]
    [InlineData("""{ "store": 0, "minutes": 1 }""")]
    [InlineData("""{ "store": 1, "minutes": 1 }""")]
    [InlineData("")]
    [InlineData("[]")]
    public async Task Bodies_outside_the_contract_are_refused(string body)
    {
        var (owner, game, key) = await ArrangeAsync();

        var response = await AsDeviceAsync(
            key, HttpMethod.Put, $"/api/library/{game}/store-hours", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await PlayTimeAsync(owner, game)).GetProperty("minutes").ValueKind);
    }

    [Fact]
    public async Task Without_a_valid_key_nothing_is_done_and_only_epic_can_be_removed()
    {
        var (owner, game, key) = await ArrangeAsync();
        await TotalAsync(key, game, "epic", 100);

        foreach (var response in new[]
        {
            await SendAsync(null, HttpMethod.Delete, "/api/library/store-hours/epic"),
            await SendAsync(null, HttpMethod.Post, "/api/steam/sync"),
            await AsDeviceAsync("not-a-key", HttpMethod.Delete, "/api/library/store-hours/epic"),
            await AsDeviceAsync("not-a-key", HttpMethod.Put, $"/api/library/{game}/store-hours", new { store = "epic", minutes = 900 }),
        })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var other = await AsDeviceAsync(key, HttpMethod.Delete, "/api/library/store-hours/heroic");
        Assert.False(other.IsSuccessStatusCode);
        Assert.Equal(100, await MinutesAsync(owner, game));
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, Title);
        return (owner, game, await PairAsync(owner));
    }

    private async Task TotalAsync(string key, int game, string store, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/store-hours", new { store, minutes }));

    private async Task RemoveEpicAsync(string key) =>
        Assert.Equal(HttpStatusCode.NoContent, (await AsDeviceAsync(key, HttpMethod.Delete, "/api/library/store-hours/epic")).StatusCode);

    private async Task ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/sessions/{session}", new { startedAt, minutes }));

    private async Task TypeAsync(User user, int game, int minutes) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes }));

    private async Task SyncSteamAsync(User user, int minutes)
    {
        Steam.Games = [(AppId, Title, minutes)];
        var status = await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/steam"));
        if (!status.GetProperty("isLinked").GetBoolean())
        {
            await LinkSteamAsync(user);
        }

        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
    }

    private async Task UnlinkSteamAsync(User user) =>
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(user, HttpMethod.Delete, "/api/steam")).StatusCode);

    private async Task<JsonElement> ProgressAsync(User user) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/progress"));

    private async Task<JsonElement> PlayTimeAsync(User user, int game) => (await GameAsync(user, game)).GetProperty("playTime");

    private async Task<int> MinutesAsync(User user, int game) => (await PlayTimeAsync(user, game)).GetProperty("minutes").GetInt32();
}
