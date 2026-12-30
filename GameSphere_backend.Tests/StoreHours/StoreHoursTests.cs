#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Tests.Catalog;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.StoreHours;

/// <summary>Criteria 126 on: the totals of the stores only raise the hours, and never count twice.</summary>
public sealed class StoreHoursTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int AppId = 252950;
    private const string Title = "Rocket League";
    private static int _lastCatalogId = 700_000;
    private readonly int _catalogId = Interlocked.Add(ref _lastCatalogId, 10);

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    // These tests set when a game is read next, and the background reader, which takes a game without looking at that
    // again under a lock that a test holds, would write over it.
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        base.ConfigureServices(services);
    }

    private void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    [Fact]
    public async Task The_first_epic_total_is_chosen_and_answers_the_play_time()
    {
        var (owner, game, key) = await ArrangeAsync();

        var answer = await SendTotalAsync(key, game, "epic", 700);

        AssertPlayTime(answer, 700, "epic", ("epic", 700));
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 700, "epic", ("epic", 700));
    }

    [Fact]
    public async Task A_store_total_never_lowers_and_repeats_change_nothing()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendTotalAsync(key, game, "epic", 700);
        // As stored, which has less precision than the first answer.
        var first = await ReadPlayTimeAsync(owner, game);
        var updatedAt = (await GameAsync(owner, game)).GetProperty("updatedAt").GetString();
        Wait(10);

        foreach (var minutes in new[] { 700, 300, 0 })
        {
            Assert.Equal(first.GetRawText(), (await SendTotalAsync(key, game, "epic", minutes)).GetRawText());
        }

        Assert.Equal(first.GetRawText(), (await SendTotalAsync(key, game, "heroic", 200)).GetRawText());
        Assert.Equal(updatedAt, (await GameAsync(owner, game)).GetProperty("updatedAt").GetString());
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 800), 800, "epic", ("epic", 800));
    }

    [Theory]
    [InlineData("epic")]
    [InlineData("heroic")]
    public async Task A_total_of_zero_creates_and_chooses_nothing(string store)
    {
        var (_, game, key) = await ArrangeAsync();

        AssertPlayTime(await SendTotalAsync(key, game, store, 0), null, null);
    }

    [Fact]
    public async Task Two_pcs_at_the_same_time_give_the_highest_total_once()
    {
        var (owner, game, first) = await ArrangeAsync();
        var second = await PairAsync(owner, "Second");

        var responses = await Task.WhenAll(new[] { 300, 900, 100, 900, 500, 900 }.Select((minutes, index) =>
            AsDeviceAsync(index % 2 == 0 ? first : second, HttpMethod.Put, Path(game), new { store = "epic", minutes })));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 900, "epic", ("epic", 900));
    }

    [Fact]
    public async Task Heroic_has_no_source_of_its_own_and_only_raises_the_app()
    {
        var (_, game, key) = await ArrangeAsync();

        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 200), 200, "pc", ("pc", 200));
        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 150), 200, "pc", ("pc", 200));
        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 250), 250, "pc", ("pc", 250));
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("file")]
    public async Task Typed_hours_are_not_replaced(string source)
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 60, source);

        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 500), 60, source, (source, 60));
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 900), 60, source, (source, 60), ("epic", 900));
    }

    [Fact]
    public async Task Typed_hours_keep_the_app_where_it_was()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await TypeAsync(owner, game, 60);

        AssertPlayTime(await SendTotalAsync(key, game, "epic", 900), 60, "manual", ("manual", 60), ("pc", 60), ("epic", 900));
        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 950), 60, "manual", ("manual", 60), ("pc", 60), ("epic", 900));
    }

    [Fact]
    public async Task A_store_total_raises_the_app_and_is_never_added_to_it()
    {
        var (_, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-60);
        await ReportAsync(key, game, session, start, 60);

        AssertPlayTime(await SendTotalAsync(key, game, "epic", 40), 60, "pc", ("pc", 60), ("epic", 40));
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 500), 500, "pc", ("pc", 500), ("epic", 500));
        // The same session again, which the total already has.
        AssertPlayTime(await ReportPlayTimeAsync(key, game, session, start, 60), 500, "pc", ("pc", 500), ("epic", 500));

        Wait(30);
        AssertPlayTime(await ReportPlayTimeAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-30), 30), 530, "pc", ("pc", 530), ("epic", 500));
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 510), 530, "pc", ("pc", 530), ("epic", 510));
    }

    [Fact]
    public async Task A_higher_total_takes_the_choice_from_a_platform_with_fewer_hours()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);

        AssertPlayTime(await SendTotalAsync(key, game, "epic", 50), 100, "steam", ("steam", 100), ("epic", 50));
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 300), 300, "epic", ("steam", 100), ("epic", 300));
        await SyncSteamAsync(owner, 300);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 300, "epic", ("steam", 300), ("epic", 300));
        await SyncSteamAsync(owner, 400);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 400, "steam", ("steam", 400), ("epic", 300));
    }

    [Fact]
    public async Task A_heroic_total_above_steam_is_shown_in_the_app_source()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);

        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 80), 100, "steam", ("steam", 100));
        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 300), 300, "pc", ("steam", 100), ("pc", 300));
    }

    [Fact]
    public async Task Steam_raises_an_app_that_did_not_follow_it_and_follows_from_then_on()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendTotalAsync(key, game, "heroic", 200);

        await SyncSteamAsync(owner, 100);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 200, "pc", ("steam", 100), ("pc", 200));
        await SyncSteamAsync(owner, 500);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 500, "pc", ("steam", 500), ("pc", 500));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Theory]
    [InlineData("epic")]
    [InlineData("heroic")]
    public async Task No_store_changes_the_hours_of_the_app_in_a_game_with_typed_hours(string store)
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 60);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 3);

        await SendTotalAsync(key, game, store, 900);
        await SyncSteamAsync(owner, 800);

        var playTime = await ReadPlayTimeAsync(owner, game);
        Assert.Equal("pc", playTime.GetProperty("selectedSource").GetString());
        Assert.Equal(63, playTime.GetProperty("minutes").GetInt32());
    }

    [Fact]
    public async Task A_platform_chosen_in_a_game_with_typed_hours_moves_only_between_platforms()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await TypeAsync(owner, game, 1000);
        await SyncSteamAsync(owner, 100);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "steam" }));

        // The app has more than this total, and still is not chosen.
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 300), 300, "epic", ("manual", 1000), ("steam", 100), ("pc", 1000), ("epic", 300));
        await SyncSteamAsync(owner, 400);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 400, "steam", ("manual", 1000), ("steam", 400), ("pc", 1000), ("epic", 300));
    }

    [Fact]
    public async Task The_same_heroic_total_raises_again_after_epic_is_removed()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await SendTotalAsync(key, game, "epic", 700);
        await SendTotalAsync(key, game, "heroic", 900);
        await RemoveEpicAsync(key);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 20, "pc", ("pc", 20));

        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 900), 900, "pc", ("pc", 900));
    }

    [Fact]
    public async Task The_same_heroic_total_raises_again_after_steam_is_unlinked()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 5);
        await SendTotalAsync(key, game, "heroic", 900);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 5, "pc", ("pc", 5));

        AssertPlayTime(await SendTotalAsync(key, game, "heroic", 900), 900, "pc", ("pc", 900));
    }

    [Fact]
    public async Task The_hours_of_the_app_that_started_from_epic_leave_with_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendTotalAsync(key, game, "epic", 700);
        Wait(30);
        AssertPlayTime(await ReportPlayTimeAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-30), 30), 730, "pc", ("pc", 730), ("epic", 700));

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 30, "pc", ("pc", 30));
    }

    [Fact]
    public async Task Removing_epic_keeps_only_the_sessions_of_a_raised_app()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await SendTotalAsync(key, game, "epic", 700);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 20, "pc", ("pc", 20));
    }

    [Fact]
    public async Task Removing_epic_leaves_a_game_without_sessions_without_hours()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendTotalAsync(key, game, "epic", 700);

        await RemoveEpicAsync(key);
        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Fact]
    public async Task Removing_epic_goes_back_to_the_steam_hours()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 700), 700, "epic", ("steam", 100), ("epic", 700));
        var other = await CreateGameAsync(owner, "Sessions");
        await ReportAsync(key, other, Guid.NewGuid(), Now.AddMinutes(-10), 10);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 100, "steam", ("steam", 100));
        AssertPlayTime(await ReadPlayTimeAsync(owner, other), 10, "pc", ("pc", 10));
    }

    [Fact]
    public async Task Removing_epic_raises_a_following_app_back_to_steam()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 5);
        await SendTotalAsync(key, game, "epic", 700);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 100, "pc", ("steam", 100), ("pc", 100));
        await SyncSteamAsync(owner, 120);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 120, "pc", ("steam", 120), ("pc", 120));
    }

    [Fact]
    public async Task Removing_epic_does_not_touch_an_app_that_does_not_follow_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendTotalAsync(key, game, "heroic", 200);
        await SendTotalAsync(key, game, "epic", 150);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 200, "pc", ("pc", 200));
    }

    [Fact]
    public async Task Typed_hours_end_the_link_of_the_app_to_epic()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);
        await SendTotalAsync(key, game, "epic", 700);
        await TypeAsync(owner, game, 60);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 60, "manual", ("manual", 60), ("pc", 60));
    }

    [Fact]
    public async Task Unlinking_steam_raises_the_app_back_to_epic()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 5);
        AssertPlayTime(await SendTotalAsync(key, game, "epic", 1200), 1200, "pc", ("steam", 1000), ("pc", 1200), ("epic", 1200));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 1200, "pc", ("pc", 1200), ("epic", 1200));
    }

    [Fact]
    public async Task Removing_epic_is_only_of_the_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var mine = await CreateGameAsync(owner, Title);
        var theirs = await CreateGameAsync(other, Title);
        var key = await PairAsync(owner);
        await SendTotalAsync(key, mine, "epic", 100);
        await SendTotalAsync(await PairAsync(other), theirs, "epic", 100);

        await RemoveEpicAsync(key);

        AssertPlayTime(await ReadPlayTimeAsync(owner, mine), null, null);
        AssertPlayTime(await ReadPlayTimeAsync(other, theirs), 100, "epic", ("epic", 100));
    }

    [Fact]
    public async Task Hour_achievements_follow_the_total_and_its_removal()
    {
        var (_, game, key) = await ArrangeAsync();

        await SendTotalAsync(key, game, "epic", 600);
        Assert.Equal(1, await EarnedHoursAsync(game));

        await RemoveEpicAsync(key);
        Assert.Equal(0, await EarnedHoursAsync(game));
    }

    [Theory]
    [InlineData("""{ "minutes": 1 }""")]
    [InlineData("""{ "store": "epic" }""")]
    [InlineData("""{ "store": "gog", "minutes": 1 }""")]
    [InlineData("""{ "store": 7, "minutes": 1 }""")]
    [InlineData("""{ "store": "1", "minutes": 1 }""")]
    [InlineData("""{ "store": "Epic", "minutes": 1 }""")]
    [InlineData("""{ "store": "epic, heroic", "minutes": 1 }""")]
    [InlineData("""{ "store": "epic", "minutes": -1 }""")]
    [InlineData("""{ "store": "epic", "minutes": 6000001 }""")]
    [InlineData("""{ "store": "epic", "minutes": 1.5 }""")]
    [InlineData("""{ "store": "steam-official", "minutes": 1 }""")]
    [InlineData("""{ "store": "steam-official", "steamAppId": null, "minutes": 1 }""")]
    [InlineData("""{ "store": "steam-official", "steamAppId": 0, "minutes": 1 }""")]
    [InlineData("""{ "store": "steam-official", "steamAppId": -1, "minutes": 1 }""")]
    [InlineData("""{ "store": "steam-official", "steamAppId": 2147483648, "minutes": 1 }""")]
    [InlineData("""{ "store": "steam-shortcut", "steamAppId": 252950, "minutes": 1 }""")]
    [InlineData("""{ "store": "epic", "steamAppId": 252950, "minutes": 1 }""")]
    [InlineData("""{ "store": "heroic", "steamAppId": 252950, "minutes": 1 }""")]
    [InlineData("""{ "store": "steam", "minutes": 1 }""")]
    public async Task Invalid_totals_are_refused(string body)
    {
        var (owner, game, key) = await ArrangeAsync();

        var response = await AsDeviceAsync(key, HttpMethod.Put, Path(game), new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Fact]
    public async Task The_largest_total_is_accepted_and_foreign_games_are_not_found()
    {
        var (owner, game, key) = await ArrangeAsync();
        var foreign = await CreateGameAsync((await SeedUsersAsync()).Owner, "Theirs");

        foreach (var id in new[] { foreign, 999999 })
        {
            await AssertProblemAsync(
                await AsDeviceAsync(key, HttpMethod.Put, Path(id), new { store = "epic", minutes = 1 }), HttpStatusCode.NotFound, "game_not_found");
        }

        AssertPlayTime(await SendTotalAsync(key, game, "epic", 6_000_000), 6_000_000, "epic", ("epic", 6_000_000));
        // The person on the site can send it too, as any other request.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(owner, HttpMethod.Put, Path(game), new { store = "epic", minutes = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(null, HttpMethod.Put, Path(game), new { store = "epic", minutes = 1 })).StatusCode);
    }

    [Fact]
    public async Task The_requests_of_each_person_are_limited()
    {
        var (owner, game, key) = await ArrangeAsync();
        var other = (await SeedUsersAsync()).Owner;
        var foreign = await PairAsync(other);
        for (var request = 0; request < 119; request++)
        {
            await SendTotalAsync(key, game, "epic", 1);
        }

        await RemoveEpicAsync(key);

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await AsDeviceAsync(key, HttpMethod.Put, Path(game), new { store = "epic", minutes = 1 })).StatusCode);
        await RemoveEpicAsync(foreign);
    }

    [Fact]
    public async Task A_pc_reads_steam_again_as_the_automatic_reading()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 100);
        // Read long enough ago to be asked again by a person.
        var later = Now.AddDays(3);

        await SetDueAsync(game, later);
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/sync"));
        Assert.InRange((await DueAsync(game))!.Value, later.AddSeconds(-1), later.AddSeconds(1));

        Steam.Games = [(AppId, Title, 130)];
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/sync"));
        var due = await DueAsync(game);
        Assert.True(due < later.AddDays(-1) || due > later.AddDays(1));
        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 130, "steam", ("steam", 130));
    }

    [Fact]
    public async Task A_pc_hears_why_steam_was_not_read()
    {
        var (owner, _, key) = await ArrangeAsync();

        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.Conflict, "steam_not_linked");
        await LinkSteamAsync(owner);
        Steam.Games = null;
        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.Conflict, "steam_private");
        Steam.Status = HttpStatusCode.InternalServerError;
        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.ServiceUnavailable, "steam_unavailable");
    }

    [Theory]
    [InlineData("steam-shortcut")]
    [InlineData("steam-official")]
    public async Task The_steam_totals_of_a_game_added_from_outside_only_raise_the_app(string store)
    {
        var (owner, game, key) = await ArrangeKnownAsync();

        AssertPlayTime(await SendSteamAsync(key, game, store, 200), 200, "pc", ("pc", 200));
        AssertPlayTime(await SendSteamAsync(key, game, store, 150), 200, "pc", ("pc", 200));
        AssertPlayTime(await SendSteamAsync(key, game, store, 200), 200, "pc", ("pc", 200));
        AssertPlayTime(await SendSteamAsync(key, game, store, 250), 250, "pc", ("pc", 250));

        await using var context = CreateContext();
        Assert.Null(await context.LibraryEntries.Where(entry => entry.Id == game).Select(entry => entry.SteamAppId).SingleAsync(Token));
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("file")]
    public async Task Typed_hours_are_not_replaced_by_the_steam_totals_of_the_app(string source)
    {
        var (owner, game, key) = await ArrangeKnownAsync();
        await TypeAsync(owner, game, 60, source);

        AssertPlayTime(await SendSteamAsync(key, game, "steam-shortcut", 500), 60, source, (source, 60));
        AssertPlayTime(await SendSteamAsync(key, game, "steam-official", 900), 60, source, (source, 60));
    }

    [Fact]
    public async Task The_two_totals_in_any_order_and_from_two_pcs_give_the_highest()
    {
        var (owner, game, first) = await ArrangeKnownAsync();
        var second = await PairAsync(owner, "Second");

        await SendSteamAsync(second, game, "steam-official", 900);
        await SendSteamAsync(first, game, "steam-shortcut", 300);
        await SendSteamAsync(first, game, "steam-official", 100);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), 900, "pc", ("pc", 900));
    }

    [Fact]
    public async Task A_total_of_the_app_above_a_chosen_steam_source_is_shown_in_the_app_source()
    {
        var (owner, game, key) = await ArrangeKnownAsync();
        await SyncSteamAsync(owner, 100);

        AssertPlayTime(await SendSteamAsync(key, game, "steam-shortcut", 80), 100, "steam", ("steam", 100));
        AssertPlayTime(await SendSteamAsync(key, game, "steam-shortcut", 300), 300, "pc", ("steam", 100), ("pc", 300));
    }

    [Fact]
    public async Task An_official_number_of_another_game_of_the_catalogue_changes_nothing()
    {
        var (owner, game, key) = await ArrangeKnownAsync();
        Igdb.ExternalGames = Links(AppId, _catalogId + 1);

        await AssertMismatchAsync(key, game);
        Igdb.ExternalGames = "[]";
        await AssertMismatchAsync(key, game);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Fact]
    public async Task A_game_filled_in_by_hand_takes_no_official_total()
    {
        var (owner, game, key) = await ArrangeAsync();

        await AssertMismatchAsync(key, game);

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Fact]
    public async Task Without_the_catalogue_the_official_total_is_refused_to_be_tried_later()
    {
        var (owner, game, key) = await ArrangeKnownAsync();
        Igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);

        await AssertProblemAsync(await PutOfficialAsync(key, game), HttpStatusCode.ServiceUnavailable, "catalog_unavailable");

        AssertPlayTime(await ReadPlayTimeAsync(owner, game), null, null);
    }

    [Fact]
    public async Task Ownership_is_checked_before_the_catalogue_is_asked()
    {
        var (_, _, key) = await ArrangeKnownAsync();
        var foreign = await CreateGameAsync((await SeedUsersAsync()).Owner, "Theirs");
        var asked = Igdb.Requests.Count;

        foreach (var id in new[] { foreign, 999999 })
        {
            await AssertProblemAsync(await PutOfficialAsync(key, id), HttpStatusCode.NotFound, "game_not_found");
        }

        Assert.Equal(asked, Igdb.Requests.Count);
    }

    private static string Links(int appId, int catalogId) =>
        $$$"""[{"uid":"{{{appId}}}","game":{"id":{{{catalogId}}},"name":"{{{Title}}}"}}]""";

    private async Task<(User Owner, int Game, string Key)> ArrangeKnownAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $$$"""[{"id":{{{_catalogId}}},"name":"{{{Title}}}"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = Title, catalogId = _catalogId }));
        Igdb.ExternalGames = Links(AppId, _catalogId);
        return (owner, created.GetProperty("id").GetInt32(), await PairAsync(owner));
    }

    private Task<HttpResponseMessage> PutOfficialAsync(string key, int game) =>
        AsDeviceAsync(key, HttpMethod.Put, Path(game), new { store = "steam-official", steamAppId = AppId, minutes = 100 });

    private async Task AssertMismatchAsync(string key, int game) =>
        await AssertProblemAsync(await PutOfficialAsync(key, game), HttpStatusCode.BadRequest, "steam_app_mismatch");

    private async Task<JsonElement> SendSteamAsync(string key, int game, string store, int minutes) => await ReadAsync(
        store == "steam-official"
            ? await AsDeviceAsync(key, HttpMethod.Put, Path(game), new { store, steamAppId = AppId, minutes })
            : await AsDeviceAsync(key, HttpMethod.Put, Path(game), new { store, minutes }));

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, Title);
        return (owner, game, await PairAsync(owner));
    }

    private static string Path(int game) => $"/api/library/{game}/store-hours";

    private async Task<JsonElement> SendTotalAsync(string key, int game, string store, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, Path(game), new { store, minutes }));

    private async Task RemoveEpicAsync(string key) =>
        Assert.Equal(HttpStatusCode.NoContent, (await AsDeviceAsync(key, HttpMethod.Delete, "/api/library/store-hours/epic")).StatusCode);

    private async Task<JsonElement> ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/sessions/{session}", new { startedAt, minutes }));

    private async Task<JsonElement> ReportPlayTimeAsync(string key, int game, Guid session, DateTime startedAt, int minutes) =>
        (await ReportAsync(key, game, session, startedAt, minutes)).GetProperty("playTime");

    private async Task<JsonElement> ReadPlayTimeAsync(User user, int game) => (await GameAsync(user, game)).GetProperty("playTime");

    private async Task TypeAsync(User user, int game, int minutes, string source = "manual")
    {
        if (source == "manual")
        {
            await ReadAsync(await SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes }));
            return;
        }

        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/hours/import", user);
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"title,hours\n{Title},{minutes / 60}\n"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        request.Content = new MultipartFormDataContent { { file, "file", "hours.csv" } };
        await ReadAsync(await Client.SendAsync(request, Token));
    }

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

    private async Task<int> EarnedHoursAsync(int game)
    {
        await using var context = CreateContext();
        return await context.EarnedAchievements
            .CountAsync(earned => earned.LibraryEntryId == game && earned.GameAchievement!.Metric == HourLadder.Metric, Token);
    }

    private async Task SetDueAsync(int game, DateTime due)
    {
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAchievementsDueAt, due), Token);
    }

    private async Task<DateTime?> DueAsync(int game)
    {
        await using var context = CreateContext();
        return await context.LibraryEntries.Where(entry => entry.Id == game).Select(entry => entry.SteamAchievementsDueAt).SingleAsync(Token);
    }

    private static void AssertPlayTime(JsonElement playTime, int? minutes, string? selected, params (string Source, int Minutes)[] sources)
    {
        var total = playTime.GetProperty("minutes");
        Assert.Equal(minutes, total.ValueKind == JsonValueKind.Null ? null : total.GetInt32());
        Assert.Equal(selected, playTime.GetProperty("selectedSource").GetString());
        Assert.Equal(sources, playTime.GetProperty("sources").EnumerateArray()
            .Select(source => (source.GetProperty("source").GetString()!, source.GetProperty("minutes").GetInt32())));
    }
}

/// <summary>A site without a catalogue cannot say whose a Steam number is.</summary>
public sealed class StoreHoursWithoutCatalogTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    protected override bool HasCatalog => false;

    [Fact]
    public async Task An_official_total_is_refused_as_not_available_and_the_others_are_taken()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Made up");
        var key = await PairAsync(owner);
        var path = $"/api/library/{game}/store-hours";

        await AssertProblemAsync(
            await AsDeviceAsync(key, HttpMethod.Put, path, new { store = "steam-official", steamAppId = 620, minutes = 100 }),
            HttpStatusCode.ServiceUnavailable, "catalog_unavailable");
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, path, new { store = "steam-shortcut", minutes = 100 }));
    }
}
