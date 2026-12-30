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
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using GameSphere_backend.Tests.Steam;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Corrections of the review of criteria 188 to 195.</summary>
public sealed class StoryCorrectionTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        base.ConfigureServices(services);
    }

    private static string Marks(string json) => string.Join(";", (new AutomaticReader().Read(Encoding.UTF8.GetBytes(json))?.Metrics
            ?? new Dictionary<string, long>())
        .Where(metric => metric.Key.StartsWith("auto:found:") || metric.Key.StartsWith("auto:done:"))
        .OrderBy(metric => metric.Key, StringComparer.Ordinal).Select(metric => $"{metric.Key}={metric.Value}"));

    [Theory]
    // Counted: the words that refuse a counter are part of the name of a thing when the group is before it.
    [InlineData("\"Minigame.Bomb Run\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.Best Party\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.Coffee Shop\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.Team Race\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.Hop-A-Long\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.Tug of War\"", "auto:found:minigames=1")]
    [InlineData("\"Minigame.LaserTennis\"", "auto:found:minigames=1")]
    [InlineData("\"MinigameFlag.Bomb Run_HavePlayed\"", "auto:done:minigames=1")]
    [InlineData("\"ProfileFlag.bCloudAreaCompleted\"", "auto:done:areas=1")]
    [InlineData("\"ProfileFlag.SideScrollerStationCompleted\"", "auto:done:stations=1")]
    [InlineData("\"Bench.ノ\"", "auto:found:benches=1")]
    // Not counted.
    [InlineData("\"Minigame.Settings\"", "")]
    [InlineData("\"Minigame.Tutorial\"", "")]
    [InlineData("\"Minigame.Run\"", "")]
    [InlineData("\"Minigame.Chess_Won\"", "")]
    [InlineData("\"Minigame.Chess_IsNew\"", "")]
    [InlineData("\"Bench.0_Visible\"", "")]
    [InlineData("\"Bench.Hidden\"", "")]
    [InlineData("\"Minigame.All Games\"", "")]
    [InlineData("\"Minigame.Skip Intro\"", "")]
    [InlineData("\"Bench a\"", "")]
    [InlineData("\"Area.Cloud\"", "")]
    [InlineData("\"Area.Cloud_Completed\"", "")]
    [InlineData("\"ProfileFlag.bCloudAreaDiscovered\"", "")]
    [InlineData("\"ProfileFlag.SnowGlobe_Lake_GyroComplete\"", "")]
    public void The_name_of_a_mark(string name, string expected) => Assert.Equal(expected, Marks($$"""{{{name}}:"True","gold":1}"""));

    [Fact]
    public void A_save_of_this_shape_gives_every_thing_and_a_counter_of_the_save_says_more()
    {
        string[] games = ["Bomb Run", "Tug of War", "Hop-A-Long", "LaserTennis", .. Enumerable.Range(1, 15).Select(number => $"Game {number}")];
        var fields = games.SelectMany(game => new[] { $"\"Minigame.{game}\":\"true\"", $"\"MinigameFlag.{game}_HavePlayed\":\"True\"" })
            .Concat(new[] { "Planets", "SideScroller", "Bridge", "Lift", "Kite", "Drum" }
                .Select(station => $"\"ProfileFlag.{station}StationCompleted\":\"True\""))
            .Append("\"ProfileFlag.bCloudAreaCompleted\":true").Append("\"ProfileFlag.bCageAreaCompleted\":true")
            .Append("\"ProfileFlag.SnowGlobe_Lake_GyroComplete\":true");

        Assert.Equal("auto:done:areas=2;auto:done:minigames=19;auto:done:stations=6;auto:found:minigames=19",
            Marks("{" + string.Join(',', fields) + "}"));
        Assert.Equal("", Marks("""{"Puzzle.Door_Solved":true,"Puzzle.Gate_Solved":true,"puzzlesSolved":9}"""));
        Assert.Equal("", Marks("""{"ProfileFlag.bCloudAreaCompleted":true,"areasCompleted":3}"""));
    }

    [Fact]
    public async Task Goals_of_marks_go_only_as_far_as_someone_proved_and_never_shrink()
    {
        var (first, second) = await SeedUsersAsync();
        var mine = await CreateGameAsync(first, "Invented Halls");
        var theirs = await CreateGameAsync(second, "Invented Halls");
        static string Save(int minigames) => "{\"kills\":3," + string.Join(',', Enumerable.Range(0, minigames).Select(number => $"\"Minigame.M{number}x\":true")) + "}";

        await PostAsync(first, mine, Save(19), null);
        Assert.Equal([2L, 5, 10, 15], await TargetsAsync(first, mine, "auto:found:minigames"));
        var others = await TargetsAsync(first, mine, "mobs");
        await PostAsync(second, theirs, Save(26), null);

        for (var reread = 0; reread < 3; reread++)
        {
            foreach (var (user, game) in new[] { (first, mine), (second, theirs) })
            {
                Assert.Equal([2L, 5, 10, 15, 25], await TargetsAsync(user, game, "auto:found:minigames"));
                Assert.Equal(others, await TargetsAsync(user, game, "mobs"));
            }

            // Who has only 19 does not get the goal of 25.
            Assert.Equal(["done", "done", "done", "done", "inProgress"], await StatesAsync(first, mine, "auto:found:minigames"));
            Assert.Equal(["done", "done", "done", "done", "done"], await StatesAsync(second, theirs, "auto:found:minigames"));
            await using (var context = CreateContext())
            {
                await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);
            }

            using var scope = Services.CreateScope();
            await ActivatorUtilities.CreateInstance<SaveRereader>(scope.ServiceProvider).RereadOutdatedAsync(Token);
        }
    }

    private async Task<List<string?>> StatesAsync(User user, int game, string metric) => (await ItemsAsync(user, game))
        .Where(item => item.GetProperty("metric").GetString() == metric).OrderBy(item => item.GetProperty("target").GetInt64())
        .Select(item => item.GetProperty("state").GetString()).ToList();

    [Fact]
    public async Task A_single_thing_leaves_the_save_unread_and_the_game_not_fixed()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Single");

        await PostAsync(owner, game, """{"Bench.0":true}""", null);

        await using var context = CreateContext();
        var save = await context.SaveFiles.SingleAsync(save => save.LibraryEntryId == game, Token);
        Assert.Equal((null, "nothing"), (save.ReaderId, save.UnreadReason));
        Assert.Null((await context.LibraryEntries.SingleAsync(entry => entry.Id == game, Token)).GameKey);
    }

    [Fact]
    public async Task A_new_playthrough_in_the_same_file_is_not_an_advance()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Again");

        await ChapterAsync(owner, game, "Third", 900, 1);
        // Less than before: it starts again, so the third chapter does not come before the first.
        await ChapterAsync(owner, game, "First", 5, 2);
        Assert.Empty(await ChapterStatesAsync(owner, game));
        await ChapterAsync(owner, game, "Second", 40, 3);

        Assert.Equal(["done"], await ChapterStatesAsync(owner, game));
    }

    [Fact]
    public async Task A_name_or_all_in_steam_never_hides_and_the_number_given_later_compares_at_once()
    {
        var (owner, _) = await SeedUsersAsync();
        const int app = 776_001;
        Igdb.Games = $$"""[{"id":776000,"name":"Invented Later"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = "Invented Later", catalogId = 776000 }));
        var game = created.GetProperty("id").GetInt32();
        await PostAsync(owner, game, """{"wins":1}""", null);
        var before = await TargetsAsync(owner, game, "auto:wins");
        Igdb.ExternalGames = $$$"""[{"uid":"{{{app}}}","game":{"id":776000,"name":"Invented Later"}}]""";
        Steam.Achievements[app] = [new("a", 60, Description: $"Win {before[0]} matches"), new("b", 60, Description: "Win all matches")];
        var key = await PairAsync(owner);

        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/steam-record",
            new { steamAppId = app, achievements = new[] { new { name = "b" } } }));

        Assert.Equal(before.Skip(1), await TargetsAsync(owner, game, "auto:wins"));
    }

    [Fact]
    public async Task No_more_than_200_chapters_are_kept_for_an_entry()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Endless");

        await using var context = CreateContext();
        context.ChapterSightings.AddRange(Enumerable.Range(0, 199).Select(number => new Features.Achievements.ChapterSighting
        {
            LibraryEntryId = game, FileName = "old.sav", Chapter = $"{number:D64}", Totals = "{}", Turn = number,
        }));
        await context.SaveChangesAsync(Token);
        for (var chapter = 0; chapter < 3; chapter++)
        {
            await ChapterAsync(owner, game, $"Part {chapter}x", chapter, chapter + 1);
        }

        Assert.Equal(200, await context.ChapterSightings.CountAsync(seen => seen.LibraryEntryId == game, Token));
    }

    private Task ChapterAsync(User user, int game, string chapter, int gold, int day) => PostAsync(
        user, game, $$"""{"FurthestChapter":"{{chapter}}","goldCollected":{{gold}}}""",
        new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(day));

    private async Task PostAsync(User user, int game, string content, DateTimeOffset? date)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        var part = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var form = new MultipartFormDataContent { { part, "file", "save.sav" } };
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

    private async Task<List<long>> TargetsAsync(User user, int game, string metric) => (await ItemsAsync(user, game))
        .Where(item => item.GetProperty("metric").GetString() == metric).Select(item => item.GetProperty("target").GetInt64()).Order().ToList();

    private async Task<List<string?>> ChapterStatesAsync(User user, int game) => (await ItemsAsync(user, game))
        .Where(item => item.GetProperty("metric").GetString() == "chapters-passed")
        .Select(item => item.GetProperty("state").GetString()).ToList();
}
