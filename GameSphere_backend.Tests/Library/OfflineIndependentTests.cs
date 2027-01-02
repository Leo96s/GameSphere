#nullable enable

using System;
using System.Globalization;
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

namespace GameSphere_backend.Tests.Library;

/// <summary>Cases taken from the contract of the offline mode, points 1 to 4.</summary>
public sealed class OfflineIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    private static string Iso(DateTime moment) => new DateTimeOffset(moment).ToString("O", CultureInfo.InvariantCulture);

    // Exactly what the app sends: see the test of the same literals in GameSphere_desktop.Tests.
    public static TheoryData<string, string, string?> AppRequests => new()
    {
        { "PUT", "status", """{"status":"paused"}""" },
        { "PUT", "color", """{"color":"red"}""" },
        { "PUT", "review", """{"score":7,"text":"Bom, \u00E9."}""" },
        { "DELETE", "review", null },
        { "PUT", "hours", """{"minutes":600}""" },
        { "PUT", "hours/source", """{"source":"manual"}""" },
    };

    [Theory]
    [MemberData(nameof(AppRequests))]
    public async Task The_exact_requests_of_the_app_are_accepted_twice_with_the_key_of_the_pc(string method, string what, string? body)
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 60, null);
        Clock.Advance(TimeSpan.FromHours(1));
        var path = $"/api/library/{game}/{what}?changedAt={Uri.EscapeDataString(Iso(Now.AddMinutes(-5)))}";

        for (var time = 0; time < 2; time++)
        {
            var response = await AsDeviceAsync(key, new HttpMethod(method), path, body is null ? null : JsonSerializer.Deserialize<JsonElement>(body));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Site_and_pc_newest_wins_for_every_field_whoever_arrives_first()
    {
        var (owner, game, key) = await ArrangeAsync();
        await TypeAsync(owner, game, 60, null);
        Clock.Advance(TimeSpan.FromHours(2));
        var old = Iso(Now.AddHours(-1));

        // The site, which says no date, against an older change of the PC.
        foreach (var (path, site, app) in new (string, object, object)[]
        {
            ("status", new { status = "completed" }, new { status = "paused" }),
            ("color", new { color = "red" }, new { color = "pink" }),
            ("review", new { score = 9, text = "site" }, new { score = 2, text = "app" }),
            ("hours", new { minutes = 900 }, new { minutes = 100 }),
        })
        {
            await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/{path}", site));
            var before = (await GameAsync(owner, game)).GetRawText();

            var late = await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/{path}?changedAt={Uri.EscapeDataString(old)}", app);
            await AssertProblemAsync(late, HttpStatusCode.Conflict, "change_outdated");
            Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());

            // The same value as the site, older: not a conflict.
            await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/{path}?changedAt={Uri.EscapeDataString(old)}", site));
            Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());

            // Made after the one of the site, it wins.
            Clock.Advance(TimeSpan.FromMinutes(10));
            await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put,
                $"/api/library/{game}/{path}?changedAt={Uri.EscapeDataString(Iso(Now.AddMinutes(-1)))}", app));
            Assert.NotEqual(before, (await GameAsync(owner, game)).GetRawText());
        }
    }

    [Fact]
    public async Task Another_person_does_not_reach_the_game_with_a_key()
    {
        var (owner, game, _) = await ArrangeAsync();
        var other = (await SeedUsersAsync()).Owner;
        var key = await PairAsync(other);
        var before = (await GameAsync(owner, game)).GetRawText();

        var response = await AsDeviceAsync(key, HttpMethod.Put,
            $"/api/library/{game}/status?changedAt={Uri.EscapeDataString(Iso(Now))}", new { status = "completed" });

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "game_not_found");
        Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());
    }

    // A = hours typed 200 minutes ago; B, C = one session of before, reported at 10 and at 60 minutes.
    [Theory]
    [InlineData("ABC")]
    [InlineData("BAC")]
    [InlineData("BCA")]
    public async Task A_session_played_before_the_typed_hours_and_reported_in_parts_ends_the_same(string order)
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now;

        await PlayAsync(owner, game, key, start, order, sessionStart: -400, first: 10, last: 60);

        // Only the total: a known session that grows moves the source to the app with the same number, as
        // PlaySessionTests.Typed_hours_end_the_count_of_older_sessions says.
        Assert.Equal(600, (await HoursAsync(owner, game)).Item1);
    }

    // The same, with a session that crosses the moment of the change: 30 of its 60 minutes are after.
    [Theory]
    [InlineData("ABC")]
    [InlineData("BAC")]
    [InlineData("BCA")]
    public async Task A_session_across_the_typed_hours_and_reported_in_parts_ends_the_same(string order)
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now;

        await PlayAsync(owner, game, key, start, order, sessionStart: -230, first: 10, last: 60);

        Assert.Equal((630, "pc"), await HoursAsync(owner, game));
    }

    [Theory]
    [InlineData("ABC")]
    [InlineData("BAC")]
    [InlineData("BCA")]
    public async Task A_session_played_after_the_typed_hours_and_reported_in_parts_adds_whole(string order)
    {
        var (owner, game, key) = await ArrangeAsync();
        var start = Now;

        await PlayAsync(owner, game, key, start, order, sessionStart: -100, first: 10, last: 60);

        Assert.Equal((660, "pc"), await HoursAsync(owner, game));
    }

    [Fact]
    public async Task Late_hours_equal_to_those_of_the_site_are_not_a_conflict_after_play()
    {
        var (owner, game, key) = await ArrangeAsync();
        var appChange = Now.AddHours(-3);
        Clock.Advance(TimeSpan.FromMinutes(1));
        // Typed on the site, and then played, so the hours of the app are those that count.
        await TypeAsync(owner, game, 600, null);
        Clock.Advance(TimeSpan.FromMinutes(30));
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-25), 20);

        var response = await AsDeviceAsync(key, HttpMethod.Put,
            $"/api/library/{game}/hours?changedAt={Uri.EscapeDataString(Iso(appChange))}", new { minutes = 600 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task PlayAsync(User owner, int game, string key, DateTime now, string order, int sessionStart, int first, int last)
    {
        var session = Guid.NewGuid();
        // Typed after all the reports arrive or before them, it says the same moment.
        Clock.Advance(TimeSpan.FromMinutes(1));
        foreach (var step in order)
        {
            if (step == 'A')
            {
                await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put,
                    $"/api/library/{game}/hours?changedAt={Uri.EscapeDataString(Iso(now.AddMinutes(-200)))}", new { minutes = 600 }));
            }
            else
            {
                await ReportAsync(key, game, session, now.AddMinutes(sessionStart), step == 'B' ? first : last);
            }
        }
    }

    private async Task<(int, string)> HoursAsync(User owner, int game)
    {
        var time = (await GameAsync(owner, game)).GetProperty("playTime");
        return (time.GetProperty("minutes").GetInt32(), time.GetProperty("selectedSource").GetString()!);
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        return (owner, game, await PairAsync(owner));
    }

    private async Task TypeAsync(User owner, int game, int minutes, DateTime? at) => await ReadAsync(await SendAsync(
        owner, HttpMethod.Put, $"/api/library/{game}/hours{(at is { } moment ? $"?changedAt={Uri.EscapeDataString(Iso(moment))}" : "")}",
        new { minutes }));

    private async Task ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) => await ReadAsync(
        await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/sessions/{session}", new { startedAt, minutes }));
}
