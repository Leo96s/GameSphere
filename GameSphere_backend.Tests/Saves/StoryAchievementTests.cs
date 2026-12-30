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
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Criteria 188 on: things done, chapters learned by playing, repeats with Steam and the list of the owner.</summary>
public sealed class StoryAchievementTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Marks = """
        {"Minigame.Chess":"true","MinigameFlag.Chess_HavePlayed":"True","MinigameFlag.Chess_HaveDiscovered":"True",
         "MinigameFlag.Darts_HaveDiscovered":"True","MinigameCounter.Chess_MayWinsData":"1",
         "ProfileFlag.PlanetsStationCompleted":"True","ProfileFlag.bBridgeStationCompleted":true,"ProfileFlag.bBridgePuzzleComplete":"True",
         "Bench.0":"true","Bench.1":true,"Potion.2":"true","Potion.3":"false","Tutorial.Bench_0":"true","Settings.Potion_9":"true","TotalJumps":7}
        """;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        base.ConfigureServices(services);
    }

    [Fact]
    public void Different_things_of_a_group_are_counted_by_name_and_discovered_is_not_done()
    {
        var reading = new AutomaticReader().Read(Encoding.UTF8.GetBytes(Marks))!;

        var counted = reading.Metrics.Where(metric => metric.Key.StartsWith("auto:found:") || metric.Key.StartsWith("auto:done:"))
            .ToDictionary(metric => metric.Key, metric => metric.Value);
        Assert.Equal(
            new Dictionary<string, long>
            {
                ["auto:found:minigames"] = 2, ["auto:done:minigames"] = 1, ["auto:done:stations"] = 2, ["auto:done:puzzles"] = 1,
                ["auto:found:benches"] = 2, ["auto:found:potions"] = 1,
            },
            counted);
    }

    [Theory]
    [InlineData("""{"FurthestUnlockedChapter":"Harbour","LastSaveChapter":"Cave"}""", true)]
    [InlineData("""{"highest_chapter_reached":"Harbour"}""", true)]
    [InlineData("""{"LastSaveChapter":"Harbour","currentChapter":"Cave","gold":1}""", false)]
    [InlineData("""{"FurthestChapter":"Harbour","LatestChapter":"Cave","gold":1}""", false)]
    [InlineData("""{"FurthestChapter":"None","gold":1}""", false)]
    [InlineData("""{"FurthestChapter":"-12","gold":1}""", false)]
    [InlineData("""{"gold":1,"other":{"slot":[{"FurthestChapter":"Harbour"}]}}""", false)]
    public void Only_the_furthest_chapter_gives_an_impression(string save, bool read)
    {
        var reading = new AutomaticReader().Read(Encoding.UTF8.GetBytes(save));

        Assert.Equal(read, reading?.Chapter is not null);
        Assert.DoesNotContain("Harbour", JsonSerializer.Serialize(reading), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Passed_chapters_are_proven_by_newer_dates_of_the_same_file_and_learned_for_others()
    {
        var (first, second) = await SeedUsersAsync();
        var mine = await CreateGameAsync(first, "Invented Story");
        var theirs = await CreateGameAsync(second, "Invented Story");

        await UploadAsync(first, mine, "A", Day(1));
        Assert.Empty(await PassedAsync(first, mine));
        await UploadAsync(first, mine, "B", Day(2));
        Assert.Equal(["done"], await PassedAsync(first, mine));
        // Older, without a date, of the future or of another file: none of them is progress.
        await UploadAsync(first, mine, "Old", Day(1));
        await UploadAsync(first, mine, "Undated", null);
        await UploadAsync(first, mine, "Later", DateTimeOffset.UtcNow.AddDays(1));
        await UploadAsync(first, mine, "Slot", Day(3), "other.sav");
        Assert.Equal(["done"], await PassedAsync(first, mine));
        await UploadAsync(first, mine, "C", Day(4));
        Assert.Equal(["done", "done"], await PassedAsync(first, mine));

        // The same chapter of another person proves nothing alone: the order of one person is only of that person.
        await UploadAsync(second, theirs, "C", Day(1));
        Assert.Equal(["locked", "locked"], await PassedAsync(second, theirs));

        // With the order confirmed by two people, a third one in C has A and B passed.
        await UploadAsync(second, theirs, "A", Day(1), "two.sav");
        await UploadAsync(second, theirs, "B", Day(2), "two.sav");
        await UploadAsync(second, theirs, "C", Day(3), "two.sav");
        var third = await ThirdUserAsync();
        var game = await CreateGameAsync(third, "Invented Story");
        await UploadAsync(third, game, "C", Day(1));
        Assert.Equal(["done", "done"], await PassedAsync(third, game));

        await using var context = CreateContext();
        Assert.All(await context.ChapterSightings.ToListAsync(Token), sighting => Assert.Equal(64, sighting.Chapter.Length));
    }

    [Fact]
    public async Task An_order_against_the_known_one_is_not_learned_and_a_save_with_its_own_counter_uses_it()
    {
        var (first, second) = await SeedUsersAsync();
        var third = await ThirdUserAsync();
        var fourth = await ThirdUserAsync("fourth");
        var games = new List<int>();
        foreach (var (user, order) in new[] { (first, "AB"), (second, "AB"), (third, "BA"), (fourth, "BA") })
        {
            games.Add(await CreateGameAsync(user, "Invented Loop"));
            await UploadAsync(user, games[^1], order[..1], Day(1));
            await UploadAsync(user, games[^1], order[1..], Day(2));
        }

        var fifth = await ThirdUserAsync("fifth");
        var late = await CreateGameAsync(fifth, "Invented Loop");
        await UploadAsync(fifth, late, "B", Day(1));
        // The order that two people showed first stays: the contrary one, shown after, is not an advance.
        Assert.Equal(["done"], await PassedAsync(fifth, late));
        // What the third one saw passing in the own save stays.
        Assert.Equal(["done"], await PassedAsync(third, games[2]));
        await UploadAsync(first, games[0], "B", Day(3));
        Assert.Equal(["done"], await PassedAsync(first, games[0]));

        var other = await CreateGameAsync(first, "Invented Counted");
        await UploadBytesAsync(first, other, """{"FurthestChapter":"A","chaptersCompleted":3}""", Day(1), "save.sav");
        await UploadBytesAsync(first, other, """{"FurthestChapter":"B","chaptersCompleted":4}""", Day(2), "save.sav");
        Assert.Empty(await PassedAsync(first, other));
    }

    [Fact]
    public async Task A_generated_achievement_that_steam_already_asks_is_hidden_unless_earned()
    {
        var (owner, _) = await SeedUsersAsync();
        const int app = 774_001;
        Igdb.Games = """[{"id":774000,"name":"Invented Repeats"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = "Invented Repeats", catalogId = 774000 }));
        var game = created.GetProperty("id").GetInt32();
        await UploadBytesAsync(owner, game, """{"wins":1}""", null, "save.sav");
        var before = await ItemsAsync(owner, game);
        var targets = before.Where(item => item.GetProperty("metric").GetString() == "auto:wins")
            .Select(item => item.GetProperty("target").GetInt64()).Order().ToList();
        Steam.Achievements[app] =
        [
            new("a", 60, Description: $"Win {targets[1]} matches"),
            new("b", 60, Description: $"Win {targets[2]} matches without dying"),
        ];
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, app).SetProperty(entry => entry.HasSteamRecord, true), Token);
        }

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<SteamAchievementSets>().EnsureAsync(app, SteamAchievementSets.MaxAge, Token);
        }

        var after = (await ItemsAsync(owner, game)).Where(item => item.GetProperty("metric").GetString() == "auto:wins")
            .Select(item => item.GetProperty("target").GetInt64()).Order().ToList();
        Assert.Equal(targets.Where(target => target != targets[1]), after);
        var progress = (await GameAsync(owner, game)).GetProperty("progress");
        Assert.Equal((await ItemsAsync(owner, game)).Count, progress.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Only_an_active_admin_sees_the_unread_saves_without_anything_written_by_a_person()
    {
        var (admin, other) = await SeedUsersAsync();
        await using (var context = CreateContext())
        {
            await context.Users.Where(user => user.Id == admin.Id).ExecuteUpdateAsync(set => set.SetProperty(user => user.Role, UserRole.Admin), Token);
        }

        var game = await CreateGameAsync(other, "Private Words");
        await UploadBytesAsync(other, game, "not a save of anything !!", null, "my-secret-name.sav");
        var key = await PairAsync(admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(other, HttpMethod.Get, "/api/admin/unread-saves")).StatusCode);
        Assert.Contains((await AsDeviceAsync(key, HttpMethod.Get, "/api/admin/unread-saves")).StatusCode,
            new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
        var page = await ReadAsync(await SendAsync(admin, HttpMethod.Get, "/api/admin/unread-saves"));
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("unknown", row.GetProperty("reason").GetString());
        Assert.Equal(1, row.GetProperty("saves").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("name").ValueKind);
        Assert.DoesNotContain("Private Words", page.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret", page.GetRawText(), StringComparison.Ordinal);

        var seen = await SendAsync(admin, HttpMethod.Post, "/api/admin/unread-saves/seen", new { id = row.GetProperty("id").GetString(), reason = "unknown" });
        Assert.Equal(HttpStatusCode.NoContent, seen.StatusCode);
        var rest = await ReadAsync(await SendAsync(admin, HttpMethod.Get, "/api/admin/unread-saves"));
        Assert.Empty(rest.GetProperty("items").EnumerateArray());
    }

    private static DateTimeOffset Day(int day) => new(2020, 1, day, 12, 0, 0, TimeSpan.Zero);

    private async Task<User> ThirdUserAsync(string name = "third")
    {
        var user = CreateUser($"{name}-{Guid.NewGuid():N}@example.test", "Another");
        await using var context = CreateContext();
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);
        return user;
    }

    private Task UploadAsync(User user, int game, string chapter, DateTimeOffset? date, string file = "save.sav") =>
        UploadBytesAsync(user, game, $$"""{"FurthestUnlockedChapter":"{{chapter}}"}""", date, file);

    private async Task UploadBytesAsync(User user, int game, string content, DateTimeOffset? date, string file)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        var part = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var form = new MultipartFormDataContent { { part, "file", file } };
        if (date is { } modified)
        {
            form.Add(new StringContent(modified.ToString("O", CultureInfo.InvariantCulture)), "modifiedAt");
        }

        request.Content = form;
        Assert.Equal(HttpStatusCode.Created, (await Client.SendAsync(request, Token)).StatusCode);
    }

    private async Task<List<JsonElement>> ItemsAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items")
            .EnumerateArray().ToList();

    private async Task<List<string?>> PassedAsync(User user, int game) => (await ItemsAsync(user, game))
        .Where(item => item.GetProperty("metric").GetString() == "chapters-passed")
        .Select(item => item.GetProperty("state").GetString()).ToList();
}
