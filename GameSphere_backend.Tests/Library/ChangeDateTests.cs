#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Library;

/// <summary>Changes made by hand with the moment they were made, which may arrive much later.</summary>
public sealed class ChangeDateTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    public static TheoryData<string> Changes => ["status", "color", "review", "review-delete", "hours", "source"];

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    /// <summary>The change under test, and another value for the same field.</summary>
    private static (Change Change, Change Rival) Of(string name) => name switch
    {
        "status" => (new(HttpMethod.Put, "status", new { status = "completed" }), new(HttpMethod.Put, "status", new { status = "archived" })),
        "color" => (new(HttpMethod.Put, "color", new { color = "red" }), new(HttpMethod.Put, "color", new { color = "pink" })),
        "review" => (new(HttpMethod.Put, "review", new { score = 8, text = " Good. " }), new(HttpMethod.Put, "review", new { score = 8, text = "Bad." })),
        "review-delete" => (new(HttpMethod.Delete, "review", null), new(HttpMethod.Put, "review", new { score = 3 })),
        "hours" => (new(HttpMethod.Put, "hours", new { minutes = 500 }), new(HttpMethod.Put, "hours", new { minutes = 700 })),
        _ => (new(HttpMethod.Put, "hours/source", new { source = "manual" }), new(HttpMethod.Put, "hours/source", new { source = "file" })),
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Without_a_date_the_change_counts_as_made_now(string name)
    {
        var (owner, game, change, rival) = await ArrangeAsync(name);

        await ReadAsync(await SendChangeAsync(owner, game, change));

        await AssertOutdatedAsync(owner, game, rival, Iso(Now.AddHours(-1)));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task A_newer_change_wins(string name)
    {
        var (owner, game, change, rival) = await ArrangeAsync(name);
        await ReadAsync(await SendChangeAsync(owner, game, rival, Iso(Now.AddHours(-5))));
        var before = Value(name, await GameAsync(owner, game));

        var answer = await ReadAsync(await SendChangeAsync(owner, game, change, Iso(Now.AddHours(-2))));

        Assert.NotEqual(before, Value(name, answer));
        Assert.Equal(Value(name, answer), Value(name, await GameAsync(owner, game)));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task An_older_change_is_refused_and_nothing_changes(string name)
    {
        var (owner, game, change, rival) = await ArrangeAsync(name);
        await ReadAsync(await SendChangeAsync(owner, game, rival, Iso(Now.AddHours(-2))));

        await AssertOutdatedAsync(owner, game, change, Iso(Now.AddHours(-5)));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task An_older_change_to_the_value_already_there_is_accepted_and_changes_nothing(string name)
    {
        var (owner, game, change, _) = await ArrangeAsync(name);
        await ReadAsync(await SendChangeAsync(owner, game, change, Iso(Now.AddHours(-2))));
        var before = (await GameAsync(owner, game)).GetRawText();
        var dates = await DatesAsync(game);

        var answer = await ReadAsync(await SendChangeAsync(owner, game, change, Iso(Now.AddHours(-5))));

        Assert.Equal(Value(name, JsonSerializer.Deserialize<JsonElement>(before)), Value(name, answer));
        Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());
        Assert.Equal(dates, await DatesAsync(game));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task The_same_change_sent_twice_is_not_older_than_itself(string name)
    {
        var (owner, game, change, _) = await ArrangeAsync(name);
        // More precise than what the database keeps.
        var at = Iso(WholeSecond(Now.AddHours(-2)).AddTicks(9_999_997));

        var first = await ReadAsync(await SendChangeAsync(owner, game, change, at));
        var stored = await DatesAsync(game);
        var second = await ReadAsync(await SendChangeAsync(owner, game, change, at));

        Assert.Equal(Value(name, first), Value(name, second));
        Assert.Equal(stored, await DatesAsync(game));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task A_date_in_the_future_counts_as_now(string name)
    {
        var (owner, game, change, rival) = await ArrangeAsync(name);
        await ReadAsync(await SendChangeAsync(owner, game, change, Iso(Now.AddDays(3))));
        Clock.Advance(TimeSpan.FromMinutes(1));

        var answer = await ReadAsync(await SendChangeAsync(owner, game, rival, Iso(Now)));

        Assert.Equal(Value(name, answer), Value(name, await GameAsync(owner, game)));
        await AssertOutdatedAsync(owner, game, change, Iso(Now.AddMinutes(-1)));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task A_date_that_is_not_one_is_refused(string name)
    {
        var (owner, game, change, _) = await ArrangeAsync(name);
        var before = (await GameAsync(owner, game)).GetRawText();

        foreach (var at in new[] { "", "yesterday", "2027-01-01", "2027-01-01T10:00:00", "2027-13-01T10:00:00Z", "01/01/2027 10:00:00 +00:00", "2027-01-01T10:00:00+99:00" })
        {
            var response = await SendChangeAsync(owner, game, change, at);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"'{at}' gave {(int)response.StatusCode}");
        }

        Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task A_game_of_another_user_is_not_found(string name)
    {
        var (owner, game, change, _) = await ArrangeAsync(name);
        var other = (await SeedUsersAsync()).Owner;
        var before = (await GameAsync(owner, game)).GetRawText();

        foreach (var at in new[] { null, Iso(Now.AddDays(-30)), Iso(Now) })
        {
            await AssertProblemAsync(await SendChangeAsync(other, game, change, at), HttpStatusCode.NotFound, "game_not_found");
        }

        Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task The_newest_of_two_simultaneous_changes_wins(string name)
    {
        var (owner, game, change, rival) = await ArrangeAsync(name);
        var start = Now.AddHours(-1);
        for (var round = 0; round < 8; round++)
        {
            var older = Iso(start.AddSeconds(2 * round));
            var newer = Iso(start.AddSeconds((2 * round) + 1));
            var isNewerFirst = round % 2 == 0;

            var responses = await Task.WhenAll(
                SendChangeAsync(owner, game, isNewerFirst ? change : rival, isNewerFirst ? newer : older),
                SendChangeAsync(owner, game, isNewerFirst ? rival : change, isNewerFirst ? older : newer));

            Assert.Equal(HttpStatusCode.OK, responses[isNewerFirst ? 0 : 1].StatusCode);
            Assert.Contains(responses[isNewerFirst ? 1 : 0].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
            var winner = Value(name, await ReadAsync(responses[isNewerFirst ? 0 : 1]));
            Assert.Equal(winner, Value(name, await GameAsync(owner, game)));
        }
    }

    [Fact]
    public async Task Each_field_has_its_own_date_in_utc()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        Assert.Equal((null, null, null, null), await DatesAsync(game));
        var at = WholeSecond(Now.AddHours(-3));
        var withOffset = new DateTimeOffset(at).ToOffset(TimeSpan.FromHours(2)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

        await ReadAsync(await SendChangeAsync(owner, game, Of("status").Change, withOffset));
        Assert.Equal((at, null, null, null), await DatesAsync(game));
        await ReadAsync(await SendChangeAsync(owner, game, Of("color").Change, Iso(at.AddMinutes(-1))));
        await ReadAsync(await SendChangeAsync(owner, game, Of("review").Change, Iso(at.AddMinutes(-2))));
        await ReadAsync(await SendChangeAsync(owner, game, Of("hours").Change, Iso(at.AddMinutes(-3))));

        Assert.Equal((at, at.AddMinutes(-1), at.AddMinutes(-2), at.AddMinutes(-3)), await DatesAsync(game));
        var stored = await GameAsync(owner, game);
        Assert.Equal(at.AddMinutes(-2), stored.GetProperty("review").GetProperty("reviewedAt").GetDateTime().ToUniversalTime());
        Assert.Equal(at.AddMinutes(-3), stored.GetProperty("playTime").GetProperty("sources")[0].GetProperty("recordedAt").GetDateTime().ToUniversalTime());
        // The list is sorted by the moment the server got the change.
        Assert.True(stored.GetProperty("updatedAt").GetDateTime().ToUniversalTime() > at);
    }

    [Fact]
    public async Task Importing_a_file_dates_the_hours_and_sessions_and_stores_do_not()
    {
        var (owner, game, change, _) = await ArrangeAsync("hours");
        var key = await PairAsync(owner);
        var typed = (await DatesAsync(game)).Hours;
        await ReportAsync(key, game, Guid.NewGuid(), Now.AddMinutes(-10), 10);
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/library/installed/import",
            new { games = new[] { new { title = "Celeste", minutes = 9000 } } }));
        Assert.Equal(typed, (await DatesAsync(game)).Hours);

        var before = Now;
        await ImportAsync(owner, game, 90);

        Assert.True((await DatesAsync(game)).Hours >= before.AddSeconds(-1));
        await AssertOutdatedAsync(owner, game, change, Iso(before.AddMinutes(-1)));
    }

    public static TheoryData<string> Orders => ["012", "021", "102", "120", "201", "210"];

    [Theory]
    [MemberData(nameof(Orders))]
    public async Task Late_typed_hours_give_the_same_total_in_any_order(string order)
    {
        var (owner, game, key) = await ArrangeSessionsAsync();
        var now = WholeSecond(Now);
        var steps = new Func<Task>[]
        {
            () => TypeAsync(owner, game, 600, now.AddMinutes(-200)),
            () => ReportAsync(key, game, Guid.Parse("11111111-1111-1111-1111-111111111111"), now.AddMinutes(-400), 60),
            () => ReportAsync(key, game, Guid.Parse("22222222-2222-2222-2222-222222222222"), now.AddMinutes(-100), 30),
        };

        foreach (var step in order.Select(digit => digit - '0'))
        {
            await steps[step]();
        }

        AssertPlayTime(await GameAsync(owner, game), 630, "pc", ("manual", 600), ("pc", 630));
        await using var context = CreateContext();
        Assert.True(await context.EarnedAchievements.AnyAsync(
            earned => earned.LibraryEntryId == game && earned.GameAchievement!.Metric == "hours", Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sessions_before_late_typed_hours_do_not_add_to_them(bool changeFirst)
    {
        var (owner, game, key) = await ArrangeSessionsAsync();
        var now = WholeSecond(Now);

        if (changeFirst)
        {
            await TypeAsync(owner, game, 500, now.AddMinutes(-200));
        }

        await ReportAsync(key, game, Guid.NewGuid(), now.AddMinutes(-400), 60);
        if (!changeFirst)
        {
            await TypeAsync(owner, game, 500, now.AddMinutes(-200));
        }

        AssertPlayTime(await GameAsync(owner, game), 500, "manual", ("manual", 500), ("pc", 500));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_around_the_moment_of_the_typed_hours_adds_only_what_came_after(bool changeFirst)
    {
        var (owner, game, key) = await ArrangeSessionsAsync();
        var now = WholeSecond(Now);

        if (changeFirst)
        {
            await TypeAsync(owner, game, 500, now.AddMinutes(-200));
        }

        await ReportAsync(key, game, Guid.NewGuid(), now.AddMinutes(-230), 60);
        if (!changeFirst)
        {
            await TypeAsync(owner, game, 500, now.AddMinutes(-200));
        }

        AssertPlayTime(await GameAsync(owner, game), 530, "pc", ("manual", 500), ("pc", 530));
        // A resend of the change, whose answer was lost.
        await TypeAsync(owner, game, 500, now.AddMinutes(-200));
        AssertPlayTime(await GameAsync(owner, game), 530, "pc", ("manual", 500), ("pc", 530));
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public async Task A_late_chosen_source_gives_the_same_total_in_any_order(string order)
    {
        var (owner, game, key) = await ArrangeSessionsAsync();
        await TypeAsync(owner, game, 100, null);
        await ImportAsync(owner, game, 200);
        Clock.Advance(TimeSpan.FromHours(10));
        var now = WholeSecond(Now);
        var steps = new Func<Task>[]
        {
            async () => await ReadAsync(await SendChangeAsync(owner, game, Of("source").Change, Iso(now.AddMinutes(-200)))),
            () => ReportAsync(key, game, Guid.Parse("11111111-1111-1111-1111-111111111111"), now.AddMinutes(-400), 60),
            () => ReportAsync(key, game, Guid.Parse("22222222-2222-2222-2222-222222222222"), now.AddMinutes(-100), 30),
        };

        foreach (var step in order.Select(digit => digit - '0'))
        {
            await steps[step]();
        }

        AssertPlayTime(await GameAsync(owner, game), 130, "pc", ("manual", 100), ("file", 200), ("pc", 130));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sessions_before_a_late_chosen_source_do_not_add_to_it(bool changeFirst)
    {
        var (owner, game, key) = await ArrangeSessionsAsync();
        await TypeAsync(owner, game, 100, null);
        await ImportAsync(owner, game, 200);
        Clock.Advance(TimeSpan.FromHours(10));
        var now = WholeSecond(Now);
        Func<Task> choose = async () => await ReadAsync(await SendChangeAsync(owner, game, Of("source").Change, Iso(now.AddMinutes(-200))));

        if (changeFirst)
        {
            await choose();
        }

        await ReportAsync(key, game, Guid.NewGuid(), now.AddMinutes(-400), 60);
        if (!changeFirst)
        {
            await choose();
        }

        AssertPlayTime(await GameAsync(owner, game), 100, "manual", ("manual", 100), ("file", 200), ("pc", 100));
    }

    private async Task<(User Owner, int Game, Change Change, Change Rival)> ArrangeAsync(string name)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        var (change, rival) = Of(name);
        if (name == "review-delete")
        {
            await ReadAsync(await SendChangeAsync(owner, game, Of("review").Change));
        }
        else if (name == "source")
        {
            await TypeAsync(owner, game, 60, null);
            await ImportAsync(owner, game, 90);
        }

        // So the tests have room for moments after the preparation.
        Clock.Advance(TimeSpan.FromHours(10));
        return (owner, game, change, rival);
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeSessionsAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        return (owner, game, await PairAsync(owner));
    }

    private Task<HttpResponseMessage> SendChangeAsync(User user, int game, Change change, string? at = null) =>
        SendAsync(user, change.Method, $"/api/library/{game}/{change.Path}{(at is null ? "" : $"?changedAt={Uri.EscapeDataString(at)}")}", change.Body);

    private async Task TypeAsync(User owner, int game, int minutes, DateTime? at) => await ReadAsync(
        await SendChangeAsync(owner, game, new(HttpMethod.Put, "hours", new { minutes }), at is { } moment ? Iso(moment) : null));

    private async Task ImportAsync(User owner, int game, int minutes)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/hours/import", owner);
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(FormattableString.Invariant($"game,hours\nCeleste,{minutes / 60.0}")));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        request.Content = new MultipartFormDataContent { { file, "file", "hours.csv" } };
        await ReadAsync(await Client.SendAsync(request, Token));
    }

    private async Task ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) => await ReadAsync(
        await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/sessions/{session}", new { startedAt, minutes }));

    private async Task AssertOutdatedAsync(User owner, int game, Change change, string at)
    {
        var before = (await GameAsync(owner, game)).GetRawText();
        var dates = await DatesAsync(game);

        var response = await SendChangeAsync(owner, game, change, at);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "change_outdated");
        Assert.Equal(before, (await GameAsync(owner, game)).GetRawText());
        Assert.Equal(dates, await DatesAsync(game));
    }

    private async Task<(DateTime? Status, DateTime? Color, DateTime? Review, DateTime? Hours)> DatesAsync(int game)
    {
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.AsNoTracking().SingleAsync(found => found.Id == game, Token);
        return (entry.StatusChangedAt, entry.ColorChangedAt, entry.ReviewChangedAt, entry.HoursChangedAt);
    }

    private static string Value(string name, JsonElement game) => name switch
    {
        "status" => game.GetProperty("status").GetString()!,
        "color" => game.GetProperty("cardColor").GetString()!,
        "review" or "review-delete" => game.GetProperty("review") is { ValueKind: JsonValueKind.Object } review
            ? $"{review.GetProperty("score").GetInt32()} {review.GetProperty("text").GetString()}"
            : "none",
        _ => $"{game.GetProperty("playTime").GetProperty("selectedSource").GetString()} {game.GetProperty("playTime").GetProperty("minutes").GetRawText()}",
    };

    private static void AssertPlayTime(JsonElement game, int minutes, string selected, params (string Source, int Minutes)[] sources)
    {
        var time = game.GetProperty("playTime");
        Assert.Equal(
            (minutes, selected),
            (time.GetProperty("minutes").GetInt32(), time.GetProperty("selectedSource").GetString()!));
        Assert.Equal(
            sources.Order().ToList(),
            time.GetProperty("sources").EnumerateArray()
                .Select(source => (source.GetProperty("source").GetString()!, source.GetProperty("minutes").GetInt32()))
                .Order().ToList());
    }

    private static DateTime WholeSecond(DateTime moment) => new(moment.Ticks - (moment.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);

    private static string Iso(DateTime moment) => moment.ToString("O", CultureInfo.InvariantCulture);

    private sealed record Change(HttpMethod Method, string Path, object? Body);
}
