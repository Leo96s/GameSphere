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
using GameSphere_backend.Enums;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using GameSphere_backend.Tests.Steam;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Contract of PR 8B, parts B, C, D and the upload, derived from the contract alone.</summary>
public sealed class StoryApiIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        base.ConfigureServices(services);
    }

    private static DateTimeOffset Day(int day) => new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero).AddDays(day);

    private async Task<User> NewUserAsync()
    {
        var user = CreateUser($"p-{Guid.NewGuid():N}@example.test", "Another");
        await using var context = CreateContext();
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);
        return user;
    }

    private async Task<HttpStatusCode> PostAsync(User user, int game, string content, string? modifiedAt, string file = "save.sav")
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        var part = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var form = new MultipartFormDataContent { { part, "file", file } };
        if (modifiedAt is not null)
        {
            form.Add(new StringContent(modifiedAt), "modifiedAt");
        }

        request.Content = form;
        return (await Client.SendAsync(request, Token)).StatusCode;
    }

    private async Task ChapterAsync(User user, int game, int chapter, int? day, string file = "save.sav") => Assert.Equal(
        HttpStatusCode.Created,
        await PostAsync(user, game, $$"""{"FurthestChapter":"Invented {{(char)('A' + chapter)}}"}""",
            day is { } d ? Day(d).ToString("O", CultureInfo.InvariantCulture) : null, file));

    private async Task<List<JsonElement>> ItemsAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items")
            .EnumerateArray().ToList();

    /// <returns>How many chapters show as done, and how many achievements of chapters there are.</returns>
    private async Task<(int Done, int Total)> ChaptersAsync(User user, int game)
    {
        var chapters = (await ItemsAsync(user, game)).Where(item => item.GetProperty("metric").GetString() == "chapters-passed").ToList();
        Assert.Equal(chapters.Count, chapters.Select(item => item.GetProperty("target").GetInt64()).Distinct().Count());
        return (chapters.Count(item => item.GetProperty("state").GetString() == "done"), chapters.Count);
    }

    // B: a simple model. Chapters go in one order, and in each playthrough the date grows with the chapter.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Random_events_never_prove_more_than_was_reached_and_never_lose(int seed)
    {
        var random = new Random(seed);
        var title = $"Invented Random {seed}";
        var players = new List<(User User, int Game)>();
        for (var index = 0; index < 3; index++)
        {
            var user = await NewUserAsync();
            players.Add((user, await CreateGameAsync(user, title)));
        }

        var highest = new int[3];
        var done = new int[3];
        var total = 0;
        var log = new StringBuilder();
        for (var step = 0; step < 45; step++)
        {
            var who = random.Next(3);
            var chapter = random.Next(8);
            int? day = random.Next(6) == 0 ? null : chapter * 10 + random.Next(2);
            var file = random.Next(4) == 0 ? "other.sav" : "save.sav";
            log.Append($"{who}:{chapter}@{day}/{file[0]} ");
            highest[who] = Math.Max(highest[who], chapter);
            await ChapterAsync(players[who].User, players[who].Game, chapter, day, file);
            var now = await ChaptersAsync(players[who].User, players[who].Game);
            Assert.True(now.Done <= highest[who], $"unproved: {now.Done} > {highest[who]} after {log}");
            Assert.True(now.Done >= done[who], $"lost after {log}");
            Assert.True(now.Total >= total, $"set shrank after {log}");
            done[who] = now.Done;
            total = now.Total;
        }

        Assert.Equal(done.Max(), total);
        for (var reread = 0; reread < 2; reread++)
        {
            await RereadAllAsync();
        }

        for (var who = 0; who < 3; who++)
        {
            Assert.Equal((done[who], total), await ChaptersAsync(players[who].User, players[who].Game));
        }
    }

    private async Task RereadAllAsync()
    {
        await using (var context = CreateContext())
        {
            await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);
        }

        using var scope = Services.CreateScope();
        await ActivatorUtilities.CreateInstance<SaveRereader>(scope.ServiceProvider).RereadOutdatedAsync(Token);
    }

    [Fact]
    public async Task More_than_ten_versions_keep_every_chapter_and_a_first_save_in_the_middle_proves_none()
    {
        var user = await NewUserAsync();
        var game = await CreateGameAsync(user, "Invented Long");
        await ChapterAsync(user, game, 5, 0);
        Assert.Equal((0, 0), await ChaptersAsync(user, game));
        for (var chapter = 6; chapter < 19; chapter++)
        {
            await ChapterAsync(user, game, chapter, chapter);
        }

        Assert.Equal((13, 13), await ChaptersAsync(user, game));
        await RereadAllAsync();
        Assert.Equal((13, 13), await ChaptersAsync(user, game));
        var difficulties = (await ItemsAsync(user, game)).Where(item => item.GetProperty("metric").GetString() == "chapters-passed")
            .OrderBy(item => item.GetProperty("target").GetInt64()).Select(item => item.GetProperty("difficulty").ToString().ToLowerInvariant()).ToList();
        Assert.Equal(3, difficulties.Take(3).Count(value => value == difficulties[0]));
        Assert.Equal(4, difficulties.Distinct().Count());
    }

    [Fact]
    public async Task Two_people_sending_at_once_neither_fail_nor_duplicate()
    {
        var first = await NewUserAsync();
        var second = await NewUserAsync();
        var one = await CreateGameAsync(first, "Invented Together");
        var two = await CreateGameAsync(second, "Invented Together");
        for (var chapter = 0; chapter < 8; chapter++)
        {
            await Task.WhenAll(ChapterAsync(first, one, chapter, chapter), ChapterAsync(second, two, chapter, chapter));
        }

        Assert.Equal((7, 7), await ChaptersAsync(first, one));
        Assert.Equal((7, 7), await ChaptersAsync(second, two));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("2020-05-01T10:00:00+05:30", true)]
    [InlineData("1989-12-31T23:59:59Z", false)]
    [InlineData("1990-01-01T00:00:00Z", true)]
    [InlineData("+4", true)]
    [InlineData("+6", false)]
    public async Task The_date_of_the_upload_is_kept_only_when_it_can_be_true(string? sent, bool kept)
    {
        var user = await NewUserAsync();
        var game = await CreateGameAsync(user, "Invented Dates");
        if (sent is ['+', ..])
        {
            sent = Clock.GetUtcNow().AddMinutes(int.Parse(sent[1..], CultureInfo.InvariantCulture)).ToString("O", CultureInfo.InvariantCulture);
        }

        Assert.Equal(HttpStatusCode.Created, await PostAsync(user, game, """{"gold":1}""", sent));

        await using var context = CreateContext();
        var stored = (await context.SaveFiles.SingleAsync(save => save.LibraryEntryId == game, Token)).FileModifiedAt;
        Assert.Equal(kept, stored is not null);
        if (kept)
        {
            Assert.Equal(DateTimeOffset.Parse(sent!, CultureInfo.InvariantCulture).UtcDateTime, stored!.Value, TimeSpan.FromMilliseconds(1));
        }
    }

    [Fact]
    public async Task No_name_of_the_save_reaches_answers_logs_or_the_database()
    {
        var user = await NewUserAsync();
        var game = await CreateGameAsync(user, "Invented Quiet");
        Assert.Equal(HttpStatusCode.Created, await PostAsync(user, game,
            """{"Bench.Zyxthing":true,"Bench.Qwvthing":true,"FurthestChapter":"Zyxchapter"}""", Day(1).ToString("O", CultureInfo.InvariantCulture)));

        var answer = JsonSerializer.Serialize(await ItemsAsync(user, game));
        await using var context = CreateContext();
        var stored = JsonSerializer.Serialize(await context.SaveMetrics.Select(metric => new { metric.Key, metric.Value }).ToListAsync(Token))
            + JsonSerializer.Serialize(await context.ChapterSightings.Select(seen => new { seen.Chapter, seen.FileName }).ToListAsync(Token));
        var logs = JsonSerializer.Serialize(Logs);
        foreach (var name in new[] { "zyxthing", "qwvthing", "zyxchapter" })
        {
            Assert.DoesNotContain(name, answer + stored + logs, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task<(User User, int Game)> SteamPlayerAsync(int app, string title)
    {
        var user = await NewUserAsync();
        Igdb.Games = $$"""[{"id":{{app}},"name":"{{title}}"}]""";
        var created = await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/library", new { title, catalogId = app }));
        return (user, created.GetProperty("id").GetInt32());
    }

    private async Task ReadSteamAsync(int game, int app, params StubAchievement[] list)
    {
        Steam.Achievements[app] = [.. list];
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app).SetProperty(entry => entry.HasSteamRecord, true), Token);
        }

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamAchievementSets>().EnsureAsync(app, SteamAchievementSets.MaxAge, Token);
    }

    private async Task<List<long>> TargetsAsync(User user, int game, string metric) => (await ItemsAsync(user, game))
        .Where(item => item.GetProperty("metric").GetString() == metric).Select(item => item.GetProperty("target").GetInt64()).Order().ToList();

    [Fact]
    public async Task A_hidden_steam_achievement_does_not_show_its_condition_by_what_disappears()
    {
        var (user, game) = await SteamPlayerAsync(775_001, "Invented Secret");
        await PostAsync(user, game, """{"wins":1}""", null);
        var before = await TargetsAsync(user, game, "auto:wins");

        await ReadSteamAsync(game, 775_001, new StubAchievement("secret", 10, true, $"Win {before[1]} matches"));

        Assert.Equal(before, await TargetsAsync(user, game, "auto:wins"));
    }

    [Fact]
    public async Task All_chapters_of_steam_does_not_hide_the_first_chapter_passed()
    {
        var (user, game) = await SteamPlayerAsync(775_002, "Invented Whole");
        await ChapterAsync(user, game, 0, 1);
        await ChapterAsync(user, game, 1, 2);

        await ReadSteamAsync(game, 775_002, new StubAchievement("end", 10, false, "Complete all chapters"));

        Assert.Equal([1L], await TargetsAsync(user, game, "chapters-passed"));
    }

    [Fact]
    public async Task All_chapters_of_steam_does_not_hide_one_chapter_from_who_did_not_earn_it()
    {
        var author = await NewUserAsync();
        var theirs = await CreateGameAsync(author, "Invented Ending");
        await ChapterAsync(author, theirs, 0, 1);
        await ChapterAsync(author, theirs, 1, 2);
        var (user, game) = await SteamPlayerAsync(775_004, "Invented Ending");
        await ChapterAsync(user, game, 0, 1);
        Assert.Equal([1L], await TargetsAsync(user, game, "chapters-passed"));

        await ReadSteamAsync(game, 775_004, new StubAchievement("end", 10, false, "Complete all chapters"));

        Assert.Equal([1L], await TargetsAsync(user, game, "chapters-passed"));
    }

    [Fact]
    public async Task Another_person_without_the_steam_list_still_sees_the_generated_one_and_totals_agree()
    {
        var (user, game) = await SteamPlayerAsync(775_003, "Invented Shared");
        await PostAsync(user, game, """{"wins":1}""", null);
        var before = await TargetsAsync(user, game, "auto:wins");
        var other = await NewUserAsync();
        var theirs = await CreateGameAsync(other, "Invented Shared");
        await PostAsync(other, theirs, """{"wins":1}""", null);
        var otherBefore = await TargetsAsync(other, theirs, "auto:wins");

        await ReadSteamAsync(game, 775_003, new StubAchievement("a", 10, false, $"Win {before[^1]} matches"));

        Assert.Equal(before.SkipLast(1), await TargetsAsync(user, game, "auto:wins"));
        Assert.Equal(otherBefore, await TargetsAsync(other, theirs, "auto:wins"));
        Assert.Contains((await ItemsAsync(user, game)), item => item.GetProperty("metric").GetString() == "hours");
        foreach (var (who, id) in new[] { (user, game), (other, theirs) })
        {
            Assert.Equal((await ItemsAsync(who, id)).Count, (await GameAsync(who, id)).GetProperty("progress").GetProperty("total").GetInt32());
        }
    }

    private async Task<User> AdminAsync(bool active = true)
    {
        var admin = await NewUserAsync();
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == admin.Id).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.Role, UserRole.Admin).SetProperty(user => user.isActive, active), Token);
        return admin;
    }

    private async Task<JsonElement> UnreadAsync(User admin, int page = 1) =>
        await ReadAsync(await SendAsync(admin, HttpMethod.Get, $"/api/admin/unread-saves?page={page}"));

    [Fact]
    public async Task The_page_of_the_owner_refuses_others_and_pages_and_keeps_one_game_per_row()
    {
        var admin = await AdminAsync();
        var inactive = await AdminAsync(active: false);
        var person = await NewUserAsync();
        var first = await CreateGameAsync(person, "Invented Unread One");
        var second = await CreateGameAsync(person, "Invented Unread Two");
        // The other test of this page can have left a row.
        var before = (await UnreadAsync(admin)).GetProperty("items").GetArrayLength();
        await PostAsync(person, first, "words of no format !!", null, "hidden-name.sav");
        await PostAsync(person, second, "more words of no format !!", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(null, HttpMethod.Get, "/api/admin/unread-saves")).StatusCode);
        foreach (var who in new[] { person, inactive })
        {
            Assert.Contains((await SendAsync(who, HttpMethod.Get, "/api/admin/unread-saves")).StatusCode,
                new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
            Assert.Contains((await SendAsync(who, HttpMethod.Post, "/api/admin/unread-saves/seen", new { reason = "unknown" })).StatusCode,
                new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
        }

        foreach (var page in new[] { 0, -1, 100_001 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Get, $"/api/admin/unread-saves?page={page}")).StatusCode);
        }

        Assert.Empty((await UnreadAsync(admin, 2)).GetProperty("items").EnumerateArray());
        var body = await UnreadAsync(admin);
        Assert.DoesNotContain("Invented Unread", body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-name", body.GetRawText(), StringComparison.Ordinal);
        // Two games without a catalogue are two rows.
        Assert.Equal(before + 2, body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task A_seen_row_comes_back_when_the_reason_changes()
    {
        var admin = await AdminAsync();
        var person = await NewUserAsync();
        var game = await CreateGameAsync(person, "Invented Changing");
        // The other tests of the class leave rows of their own.
        async Task<List<JsonElement>> RowsAsync() => [.. (await UnreadAsync(admin)).GetProperty("items").EnumerateArray()];
        static string? Id(JsonElement row) => row.GetProperty("id").GetString();
        var others = (await RowsAsync()).Select(Id).ToHashSet();
        await PostAsync(person, game, "words of no format !!", null);
        var id = Id(Assert.Single(await RowsAsync(), row => !others.Contains(Id(row))));
        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(admin, HttpMethod.Post, "/api/admin/unread-saves/seen", new { id, reason = "unknown" })).StatusCode);
        Assert.Equal(others, (await RowsAsync()).Select(Id).ToHashSet());

        await PostAsync(person, game, """{"colour":"blue"}""", null);

        var row = Assert.Single(await RowsAsync(), row => Id(row) == id);
        Assert.Equal("nothing", row.GetProperty("reason").GetString());
    }
}
