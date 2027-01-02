#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.PlaySessions;

/// <summary>Hours that come from the app, which never count twice.</summary>
public sealed class PlaySessionTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int AppId = 504230;

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    private void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    [Fact]
    public async Task A_first_session_starts_the_hours_of_the_app()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now;

        var opened = await ReportAsync(key, game, session, start, 0);
        AssertPlayTime(opened, 0, "pc", ("pc", 0));
        Wait(90);
        var closed = await ReportAsync(key, game, session, start, 90);

        AssertPlayTime(closed, 90, "pc", ("pc", 90));
        Assert.Empty(closed.GetProperty("unlocked").EnumerateArray());
        AssertPlayTime(await GameAsync(owner, game), 90, "pc", ("pc", 90));
    }

    [Fact]
    public async Task Hour_achievements_are_given_once()
    {
        var (_, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-700);

        var first = await ReportAsync(key, game, session, start, 599);
        var second = await ReportAsync(key, game, session, start, 600);
        var third = await ReportAsync(key, game, session, start, 601);

        Assert.Empty(first.GetProperty("unlocked").EnumerateArray());
        var unlocked = Assert.Single(second.GetProperty("unlocked").EnumerateArray());
        Assert.Equal(("hours", 10, "done"), (unlocked.GetProperty("metric").GetString(), unlocked.GetProperty("target").GetInt32(), unlocked.GetProperty("state").GetString()));
        Assert.Empty(third.GetProperty("unlocked").EnumerateArray());
    }

    [Fact]
    public async Task Sessions_add_to_each_other()
    {
        var (_, game, key) = await ArrangeAsync();

        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-60), 60);
        var answer = await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-30), 30);

        AssertPlayTime(answer, 90, "pc", ("pc", 90));
    }

    [Fact]
    public async Task Resends_and_old_reports_change_nothing()
    {
        var (_, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-60);
        await ReportAsync(key, game, session, start, 40);
        var expected = await ReportAsync(key, game, session, start, 40);
        AssertPlayTime(expected, 40, "pc", ("pc", 40));

        foreach (var minutes in new[] { 20, 0, 40 })
        {
            var again = await ReportAsync(key, game, session, start.AddDays(-1), minutes);
            Assert.Equal(expected.GetProperty("playTime").GetRawText(), again.GetProperty("playTime").GetRawText());
        }

        AssertPlayTime(await ReportAsync(key, game, session, start, 50), 50, "pc", ("pc", 50));
    }

    [Fact]
    public async Task The_same_session_at_the_same_time_counts_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 100);
        Wait(60);
        for (var round = 1; round <= 3; round++)
        {
            var session = Guid.NewGuid();
            var body = new { startedAt = Now.AddMinutes(-30), minutes = 30 };

            var responses = await Task.WhenAll(Enumerable.Range(0, 4)
                .Select(_ => AsDeviceAsync(key, HttpMethod.Put, Path(game, session), body)));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        }

        var stored = await GameAsync(owner, game);
        AssertPlayTime(stored, 190, "pc", ("manual", 100), ("pc", 190));
    }

    [Theory]
    [InlineData(6, 0)]
    [InlineData(-91 * 24 * 60, 0)]
    [InlineData(-60, -1)]
    [InlineData(-60, 66)]
    [InlineData(0, 6)]
    public async Task Impossible_sessions_are_refused(int startOffsetMinutes, int minutes)
    {
        var (owner, game, key) = await ArrangeAsync();

        var response = await AsDeviceAsync(key, HttpMethod.Put, Path(game, Guid.NewGuid()), new { startedAt = Now.AddMinutes(startOffsetMinutes), minutes });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "session_invalid");
        AssertPlayTime(await GameAsync(owner, game), null, null);
    }

    [Fact]
    public async Task The_limits_of_a_session_are_accepted()
    {
        var (_, game, key) = await ArrangeAsync();

        AssertPlayTime(await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(4), 0), 0, "pc", ("pc", 0));
        AssertPlayTime(await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-60), 65), 65, "pc", ("pc", 65));
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddDays(-89), 1);
    }

    [Fact]
    public async Task A_resend_is_measured_from_the_first_start()
    {
        var (_, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        await ReportAsync(key, game, session, Now, 0);

        var response = await AsDeviceAsync(key, HttpMethod.Put, Path(game, session), new { startedAt = Now.AddDays(-1), minutes = 60 });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "session_invalid");
    }

    [Fact]
    public async Task Bad_requests_and_foreign_games_are_refused()
    {
        var (owner, game, key) = await ArrangeAsync();
        var other = (await SeedUsersAsync()).Owner;
        var foreign = await CreateGameAsync(other, "Theirs");
        var body = new { startedAt = Now, minutes = 0 };

        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Put, Path(foreign, Guid.NewGuid()), body), HttpStatusCode.NotFound, "game_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await AsDeviceAsync(key, HttpMethod.Put, Path(game, Guid.NewGuid()), new { minutes = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AsDeviceAsync(key, HttpMethod.Put, Path(game, Guid.NewGuid()), new { startedAt = Now })).StatusCode);
        // The site can send sessions too, as any other request of the person.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(owner, HttpMethod.Put, Path(game, Guid.NewGuid()), body)).StatusCode);
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("file")]
    public async Task Typed_hours_are_the_new_start(string source)
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-600), 600);
        Wait(1);
        await TypeAsync(owner, game, 120, source);
        Wait(60);

        // Typed before this session, so all of it is added, even though the number went down.
        var answer = await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-30), 30);

        AssertPlayTime(answer, 150, "pc", (source, 120), ("pc", 150));
    }

    [Fact]
    public async Task Typed_hours_during_a_session_keep_only_what_came_after()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(30);
        await TypeAsync(owner, game, 500);
        Wait(30);

        // The 30 minutes before the number was typed are in it, rounded up. The rest is new.
        AssertPlayTime(await ReportAsync(key, game, session, start, 60), 529, "pc", ("manual", 500), ("pc", 529));
        Wait(10);
        AssertPlayTime(await ReportAsync(key, game, session, start, 70), 539, "pc", ("manual", 500), ("pc", 539));
    }

    [Fact]
    public async Task Typed_hours_before_the_first_report_are_the_start_of_the_app()
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now;
        Wait(30);
        await TypeAsync(owner, game, 500);
        Wait(30);

        AssertPlayTime(await ReportAsync(key, game, Guid.NewGuid(), start, 60), 529, "pc", ("manual", 500), ("pc", 529));
    }

    [Fact]
    public async Task Typed_hours_end_the_count_of_older_sessions()
    {
        var (owner, game, key) = await ArrangeAsync();
        var old = Guid.NewGuid();
        var start = Now.AddMinutes(-600);
        await ReportAsync(key, game, old, start, 100);
        Wait(1);
        await TypeAsync(owner, game, 50);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 0);

        var answer = await ReportAsync(key, game, old, start, 500);

        AssertPlayTime(answer, 50, "pc", ("manual", 50), ("pc", 50));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_of_before_does_not_undo_the_choice_of_steam(bool choiceFirst)
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        await TypeAsync(owner, game, 60);
        Wait(10);
        var start = Now;
        Wait(120);
        if (!choiceFirst)
        {
            await ReportAsync(key, game, Guid.NewGuid(), start, 60);
        }

        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "steam" });
        if (choiceFirst)
        {
            await ReportAsync(key, game, Guid.NewGuid(), start, 60);
        }

        var time = (await GameAsync(owner, game)).GetProperty("playTime");
        Assert.Equal((1000, "steam"), (time.GetProperty("minutes").GetInt32(), time.GetProperty("selectedSource").GetString()));
    }

    [Fact]
    public async Task Choosing_steam_by_hand_is_respected_and_the_app_goes_on()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "steam" });
        Wait(20);

        AssertPlayTime(await ReportAsync(key, game, session, start, 20), 1000, "steam", ("steam", 1000), ("pc", 1020));
    }

    [Fact]
    public async Task Steam_read_before_the_session_adds_the_whole_of_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(30);

        AssertPlayTime(await ReportAsync(key, game, session, start, 30), 1030, "pc", ("steam", 1000), ("pc", 1030));
    }

    [Fact]
    public async Task Steam_read_before_the_first_report_may_already_have_the_time()
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now;
        Wait(30);
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();

        AssertPlayTime(await ReportAsync(key, game, session, start, 30), 1000, "pc", ("steam", 1000), ("pc", 1000));
        Wait(10);
        AssertPlayTime(await ReportAsync(key, game, session, start, 40), 1009, "pc", ("steam", 1000), ("pc", 1009));
    }

    [Fact]
    public async Task Steam_read_during_the_session_is_not_added_again()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(30);
        await SyncSteamAsync(owner, 1030);
        AssertPlayTime(await GameAsync(owner, game), 1030, "pc", ("steam", 1030), ("pc", 1030));

        AssertPlayTime(await ReportAsync(key, game, session, start, 30), 1030, "pc", ("steam", 1030), ("pc", 1030));

        // Read after the session ended: the same time is not added a second time, and the hours never go down.
        await SyncSteamAsync(owner, 1031);
        AssertPlayTime(await GameAsync(owner, game), 1031, "pc", ("steam", 1031), ("pc", 1031));
        await SyncSteamAsync(owner, 900);
        AssertPlayTime(await GameAsync(owner, game), 1031, "pc", ("steam", 900), ("pc", 1031));
    }

    [Fact]
    public async Task Steam_does_not_change_hours_that_were_typed()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        await TypeAsync(owner, game, 60);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 0);

        await SyncSteamAsync(owner, 2000);

        AssertPlayTime(await GameAsync(owner, game), 60, "pc", ("manual", 60), ("steam", 2000), ("pc", 60));
    }

    [Fact]
    public async Task Choosing_a_steam_game_raises_the_hours_that_follow_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now, 0);
        Steam.Games = [(AppId, "Celeste", 1000), (10, "Another", 3000)];

        var answer = await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/steam/games/10/library/{game}"));

        AssertPlayTime(answer, 3000, "steam", ("steam", 3000), ("pc", 3000));
    }

    [Fact]
    public async Task Unlinking_steam_leaves_only_the_time_of_the_sessions()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(30);
        await ReportAsync(key, game, session, start, 30);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);

        AssertPlayTime(await GameAsync(owner, game), 40, "pc", ("pc", 40));
        Wait(10);
        AssertPlayTime(await ReportAsync(key, game, session, start, 30), 40, "pc", ("pc", 40));
        AssertPlayTime(await ReportAsync(key, game, session, start, 31), 41, "pc", ("pc", 41));
    }

    [Fact]
    public async Task Unlinking_steam_removes_app_hours_without_sessions()
    {
        var (owner, game, key) = await ArrangeAsync();
        var imported = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/library/installed/import",
            new { games = new[] { new { title = "Hades", steamAppId = 1145360, minutes = 300 } } }));
        var hades = imported[0].GetProperty("gameId").GetInt32();
        var typed = await CreateGameAsync(owner, "Tunic");
        await TypeAsync(owner, typed, 90);
        await ReportAsync(key, typed, Guid.NewGuid(), Now.AddMinutes(1), 0);
        await LinkSteamAsync(owner);

        await SendAsync(owner, HttpMethod.Delete, "/api/steam");

        AssertPlayTime(await GameAsync(owner, hades), null, null);
        AssertPlayTime(await GameAsync(owner, typed), 90, "pc", ("manual", 90), ("pc", 90));
        AssertPlayTime(await GameAsync(owner, game), null, null);
    }

    [Fact]
    public async Task The_app_source_is_chosen_only_when_it_exists()
    {
        var (owner, game, _) = await ArrangeAsync();
        await TypeAsync(owner, game, 60);

        await AssertProblemAsync(
            await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "pc" }),
            HttpStatusCode.BadRequest, "hours_source_missing");
    }

    [Fact]
    public async Task The_hours_never_pass_the_largest_number()
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 100_000 * 60);
        Wait(1);

        var answer = await ReportAsync(key, game, Guid.NewGuid(), Now, 3);

        Assert.Equal(100_000 * 60, answer.GetProperty("playTime").GetProperty("minutes").GetInt32());
    }

    [Fact]
    public async Task Typed_and_chosen_hours_move_the_start_of_the_app_at_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-60);
        await ReportAsync(key, game, session, start, 60);

        await TypeAsync(owner, game, 500);
        AssertPlayTime(await GameAsync(owner, game), 500, "manual", ("manual", 500), ("pc", 500));
        await TypeAsync(owner, game, 120, "file");
        AssertPlayTime(await GameAsync(owner, game), 120, "file", ("manual", 500), ("file", 120), ("pc", 120));
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "manual" });
        AssertPlayTime(await GameAsync(owner, game), 500, "manual", ("manual", 500), ("file", 120), ("pc", 500));

        // Nothing new: the choice stays.
        AssertPlayTime(await ReportAsync(key, game, session, start, 60), 500, "manual", ("manual", 500), ("file", 120), ("pc", 500));
        AssertPlayTime(await ReportAsync(key, game, Guid.NewGuid(), Now, 0), 500, "manual", ("manual", 500), ("file", 120), ("pc", 500));
        Wait(10);
        AssertPlayTime(await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-5), 5), 505, "pc", ("manual", 500), ("file", 120), ("pc", 505));
    }

    [Fact]
    public async Task The_total_does_not_depend_on_the_order_of_arrival()
    {
        var (_, game, key) = await ArrangeAsync();
        var sessions = Enumerable.Range(1, 4).Select(number => (Key: Guid.NewGuid(), Start: Now.AddMinutes(-100 * number), Minutes: 10 * number)).ToList();
        var reports = sessions.SelectMany(session => new[] { 0, session.Minutes / 2, session.Minutes, session.Minutes / 2 }
            .Select(minutes => (session.Key, session.Start, Minutes: minutes))).ToArray();
        new Random(7).Shuffle(reports);

        foreach (var report in reports)
        {
            await ReportAsync(key, game, report.Key, report.Start, report.Minutes);
        }

        AssertPlayTime(await ReportAsync(key, game, sessions[0].Key, sessions[0].Start, 0), 100, "pc", ("pc", 100));
    }

    [Fact]
    public async Task A_steam_game_without_hours_follows_steam_when_it_is_linked()
    {
        var (owner, _, key) = await ArrangeAsync();
        var imported = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/library/installed/import",
            new { games = new[] { new { title = "Hades", steamAppId = AppId } } }));
        var hades = imported[0].GetProperty("gameId").GetInt32();
        await ReportAsync(key, hades, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        Steam.Games = [(AppId, "Hades", 700)];
        await LinkSteamAsync(owner);

        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        AssertPlayTime(await GameAsync(owner, hades), 700, "pc", ("steam", 700), ("pc", 700));
    }

    [Fact]
    public async Task Steam_hours_come_back_when_it_is_linked_again()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(1), 0);
        await SendAsync(owner, HttpMethod.Delete, "/api/steam");

        await SyncSteamAsync(owner, 1000);

        AssertPlayTime(await GameAsync(owner, game), 1000, "pc", ("steam", 1000), ("pc", 1000));
    }

    [Fact]
    public async Task Typed_hours_are_read_and_dated_after_the_lock()
    {
        var (owner, game, _) = await ArrangeAsync();
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        await context.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Users" WHERE "Id" = {owner.Id} FOR UPDATE""", Token);

        var typing = SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes = 200 });
        await Task.Delay(1000, Token);
        // A session of the app, which the person cannot have seen, creates its hours while the request waits.
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "PlayTimeRecords" ("LibraryEntryId", "Source", "Minutes", "RecordedAt", "FollowsSteam", "AnchorMinutes") VALUES ({game}, 'Pc', 10, now(), false, 0)""", Token);
        Wait(10);
        var released = Now;
        await transaction.CommitAsync(Token);
        var answer = await ReadAsync(await typing);

        AssertPlayTime(answer, 200, "manual", ("manual", 200), ("pc", 200));
        Assert.All(answer.GetProperty("playTime").GetProperty("sources").EnumerateArray(),
            source => Assert.True(source.GetProperty("recordedAt").GetDateTime() >= released));
    }

    // Criterion 117: new time of a Steam game asks for its official achievements again.
    [Fact]
    public async Task New_time_of_a_steam_game_asks_for_its_achievements_again()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-60);
        var later = Now.AddDays(3);
        await SetDueAsync(game, later);

        // No minutes yet, so nothing was played.
        await ReportAsync(key, game, session, start, 0);
        Assert.True(await DueAsync(game) > Now.AddDays(1));

        await ReportAsync(key, game, session, start, 20);
        // Due now, unless the reader has already taken it.
        Assert.True(await DueAsync(game) < later.AddDays(-1) || await DueAsync(game) > later.AddDays(1));

        await SetDueAsync(game, later);
        await ReportAsync(key, game, session, start, 20);
        Assert.InRange((await DueAsync(game))!.Value, later.AddSeconds(-1), later.AddSeconds(1));
    }

    [Fact]
    public async Task Achievements_read_a_moment_ago_are_asked_again_10_minutes_after_that()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        // As after a successful reading a moment ago.
        var read = Now;
        await SetDueAsync(game, read.AddDays(7));
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-20);

        // The second report must not put it off, or a long session would never be read.
        foreach (var minutes in new[] { 15, 20 })
        {
            await ReportAsync(key, game, session, start, minutes);
            Assert.InRange((await DueAsync(game))!.Value, read.AddMinutes(10).AddSeconds(-1), read.AddMinutes(10).AddSeconds(1));
        }
    }

    [Fact]
    public async Task Without_a_linked_account_no_reading_is_asked_for()
    {
        var (_, game, key) = await ArrangeAsync();
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, AppId), Token);
        }

        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-20), 20);

        Assert.Null(await DueAsync(game));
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

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        return (owner, game, await PairAsync(owner));
    }

    private static string Path(int game, Guid session) => $"/api/library/{game}/sessions/{session}";

    private async Task<JsonElement> ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, Path(game, session), new { startedAt, minutes }));

    private async Task TypeAsync(User user, int game, int minutes, string source = "manual")
    {
        if (source == "manual")
        {
            await ReadAsync(await SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes }));
            return;
        }

        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/hours/import", user);
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"title,hours\nCeleste,{minutes / 60}\n"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        request.Content = new MultipartFormDataContent { { file, "file", "hours.csv" } };
        await ReadAsync(await Client.SendAsync(request, Token));
    }

    private async Task SyncSteamAsync(User user, int minutes)
    {
        Steam.Games = [(AppId, "Celeste", minutes)];
        var status = await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/steam"));
        if (!status.GetProperty("isLinked").GetBoolean())
        {
            await LinkSteamAsync(user);
        }

        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
    }

    private static void AssertPlayTime(JsonElement answer, int? minutes, string? selected, params (string Source, int Minutes)[] sources)
    {
        var playTime = answer.GetProperty("playTime");
        var total = playTime.GetProperty("minutes");
        Assert.Equal(minutes, total.ValueKind == JsonValueKind.Null ? null : total.GetInt32());
        Assert.Equal(selected, playTime.GetProperty("selectedSource").GetString());
        Assert.Equal(sources, playTime.GetProperty("sources").EnumerateArray()
            .Select(source => (source.GetProperty("source").GetString()!, source.GetProperty("minutes").GetInt32())));
    }
}
