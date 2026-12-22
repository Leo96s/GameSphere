#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

public sealed class AutomaticCriteriaApiTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private readonly Messages _messages = new();

    public AutomaticCriteriaApiTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(logging => logging.AddProvider(_messages).AddFilter<Messages>(null, LogLevel.Trace));
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(HourAchievementsWorker)));
    }

    [Fact]
    public async Task Names_of_people_never_leave_the_save_also_when_it_is_broken()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Names");
        var contents = new[]
        {
            """{"Zyxqua":{"kills":3},"friends":{"Zyxqua":1},"list":[{"name":"Zyxqua","value":2}]}""",
            "<save><Zyxqua kills=\"4\"/><player name=\"Zyxqua\" deaths=\"2\"/></save>",
            "<save><Zyxqua></save>",
            "<!DOCTYPE Zyxqua [<!ENTITY Zyxqua \"1\">]><Zyxqua>&Zyxqua;</Zyxqua>",
            """{"Zyxqua":""",
            "[Zyxqua]\nZyxquaKills=1\nbroken Zyxqua line",
        };

        var outputs = new List<string>();
        foreach (var content in contents)
        {
            var upload = await UploadAsync(owner, game, Utf8(content));
            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            outputs.Add(await upload.Content.ReadAsStringAsync(Token));
        }

        outputs.Add(await GetTextAsync(owner, $"/api/library/{game}/saves"));
        outputs.Add(await GetTextAsync(owner, $"/api/library/{game}/achievements"));
        await using var context = CreateContext();
        outputs.Add(JsonSerializer.Serialize(await context.SaveMetrics.Select(metric => metric.Key).ToListAsync(Token)));
        outputs.Add(JsonSerializer.Serialize(await context.GameAchievements.Select(goal => goal.GameKey + goal.Metric).ToListAsync(Token)));
        outputs.Add(string.Join('\n', _messages.All));
        Assert.All(outputs, output => Assert.DoesNotContain(PlayerName, output, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Hostile_files_are_stored_without_a_reader_and_without_errors()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Hostile");
        var random = new byte[4096];
        new Random(5).NextBytes(random);
        var values = "{\"kills\":1,\"x\":[" + string.Join(',', Enumerable.Repeat("0", 1_000_000)) + "]}";
        var contents = new[]
        {
            Utf8(Json)[..^20], random, Gzip(Utf8(Json))[..40], Gzip(new byte[40 * 1024 * 1024]),
            Base64(Gzip(Base64(Gzip(Utf8(Json))))), Gzip(Utf8(values)),
            Utf8("<!DOCTYPE a [<!ENTITY k \"5\">]><a><kills>&k;</kills></a>"),
        };

        foreach (var content in contents)
        {
            var upload = await UploadAsync(owner, game, content);
            var body = await upload.Content.ReadFromJsonAsync<JsonElement>(Token);

            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            Assert.Equal(JsonValueKind.Null, body.GetProperty("reader").ValueKind);
            Assert.Empty(body.GetProperty("metrics").EnumerateObject());
        }

        Assert.All(await AchievementsAsync(owner, game), item => Assert.Equal("hours", item.GetProperty("metric").GetString()));
    }

    [Fact]
    public void Own_readers_come_first_even_when_the_save_has_other_counters()
    {
        var catalog = Services.GetRequiredService<SaveReaderCatalog>();
        var dave = SaveSamples.Dave("""{"PlayerInfo":{},"AchieveUserData":{"AchieveKeyToCount":{}},"totalKills":99,"jumps":7}""");
        var minecraft = Utf8("""{"stats":{"minecraft:custom":{"minecraft:jump":3}},"DataVersion":3955,"totalKills":99}""");
        var rdr2 = SaveSamples.RedDeadRedemption2("The Long Road (55.4%) - 01/01/24 00:00:00");

        Assert.Equal("dave-the-diver", catalog.Read(dave)!.ReaderId);
        Assert.Equal("minecraft", catalog.Read(minecraft)!.ReaderId);
        Assert.Equal("red-dead-redemption-2", catalog.Read(rdr2)!.ReaderId);
        Assert.NotEqual(99, catalog.Read(minecraft)!.Metrics.GetValueOrDefault("mobs"));
        Assert.Equal("auto", catalog.Read(Utf8(Json))!.ReaderId);
    }

    [Fact]
    public async Task Rereading_happens_once_and_keeps_hours_steam_and_earned_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Reread");
        await UploadAsync(owner, game, Utf8(Json));
        var old = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var steamKey = SteamAchievementSets.KeyOf(4242);
        await using var context = CreateContext();
        var steam = new GameAchievement
        {
            GameKey = steamKey, Metric = SteamAchievementSets.Metric, Tier = 1, Target = 1, Difficulty = AchievementDifficulty.Easy,
        };
        context.GameAchievements.Add(steam);
        context.Set<PlayTimeRecord>().Add(new PlayTimeRecord { LibraryEntryId = game, Source = PlayTimeSource.Manual, Minutes = 600, RecordedAt = old });
        await context.SaveChangesAsync(Token);
        context.EarnedAchievements.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievementId = steam.Id, EarnedAt = old });
        await context.SaveChangesAsync(Token);
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(set => set
            .SetProperty(entry => entry.SteamAppId, 4242)
            .SetProperty(entry => entry.SelectedPlayTimeSource, PlayTimeSource.Manual), Token);
        await context.EarnedAchievements.Where(earned => earned.LibraryEntryId == game && earned.GameAchievementId != steam.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(earned => earned.EarnedAt, old), Token);
        await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).ExecuteDeleteAsync(Token);
        await context.SaveFiles.Where(save => save.LibraryEntryId == game).ExecuteUpdateAsync(set => set.SetProperty(save => save.ReaderId, (string?)null)
            .SetProperty(save => save.ReadRevision, SaveReaderCatalog.Revision - 1), Token);
        var before = await context.EarnedAchievements.AsNoTracking().Where(earned => earned.LibraryEntryId == game)
            .Select(earned => earned.GameAchievementId).ToListAsync(Token);

        await RereadAsync();

        Assert.Equal(Expected.Length, await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).CountAsync(Token));
        Assert.Equal(SaveReaderCatalog.Revision, await context.SaveFiles.AsNoTracking().Where(save => save.LibraryEntryId == game).Select(save => save.ReadRevision).SingleAsync(Token));
        var earnedAfter = await context.EarnedAchievements.AsNoTracking().Where(earned => earned.LibraryEntryId == game).ToListAsync(Token);
        Assert.Equal(before.Order(), earnedAfter.Select(earned => earned.GameAchievementId).Order());
        Assert.All(earnedAfter, earned => Assert.Equal(old, earned.EarnedAt));
        var time = await context.Set<PlayTimeRecord>().AsNoTracking().SingleAsync(record => record.LibraryEntryId == game, Token);
        Assert.Equal((600, old), (time.Minutes, time.RecordedAt));
        var page = await context.LibraryEntries.AsNoTracking().SingleAsync(entry => entry.Id == game, Token);
        Assert.Equal((4242, PlayTimeSource.Manual), (page.SteamAppId, page.SelectedPlayTimeSource));

        // A second start does not read it again.
        await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).ExecuteDeleteAsync(Token);
        await RereadAsync();
        Assert.Equal(0, await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).CountAsync(Token));
    }

    [Fact]
    public async Task Stored_save_that_is_still_unknown_is_not_read_again()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Unknown");
        await UploadAsync(owner, game, Utf8("nothing to read here"));
        await using var context = CreateContext();
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);
        await saves.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, SaveReaderCatalog.Revision - 1), Token);

        await RereadAsync();

        var save = await saves.AsNoTracking().SingleAsync(Token);
        Assert.Equal((null, SaveReaderCatalog.Revision), (save.ReaderId, save.ReadRevision));
    }

    [Fact]
    public async Task Measures_already_in_the_set_stay_and_new_ones_fill_it_up_to_40()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Priority");
        await UploadAsync(owner, game, Counters(1, "Deaths"));
        var first = await SaveMeasuresOfSetAsync();
        var theirs = await CreateGameAsync(other, "Invented Priority");

        await UploadAsync(other, theirs, Counters(1, "Jumps"));
        var second = await SaveMeasuresOfSetAsync();
        await UploadAsync(other, theirs, Counters(1, "Kills"));

        Assert.Equal(CounterVocabulary.Qualifiers.Count, first.Count);
        Assert.Equal(40, second.Count);
        Assert.Subset(second.ToHashSet(), first.ToHashSet());
        Assert.Equal(second, await SaveMeasuresOfSetAsync());
        // Hours are not one of the 40.
        Assert.Contains(await AchievementsAsync(owner, game), item => item.GetProperty("metric").GetString() == "hours");
    }

    [Fact]
    public async Task Measures_of_the_set_keep_their_progress_in_a_save_with_more_than_40()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Growing");
        await UploadAsync(owner, game, Counters(1, "Deaths"));
        var inSet = await SaveMeasuresOfSetAsync();

        // Later the same save also has counters that come first in the dictionary.
        await UploadAsync(owner, game, Counters(1_000_000, "Kills", "Deaths"));

        var progress = (await AchievementsAsync(owner, game))
            .Where(item => inSet.Contains(item.GetProperty("metric").GetString()!))
            .GroupBy(item => item.GetProperty("metric").GetString()!)
            .Where(group => group.Any(item => item.GetProperty("state").GetString() != "done"))
            .Select(group => group.Key).Order().ToList();
        Assert.Empty(progress);
    }

    [Fact]
    public async Task Simultaneous_saves_with_different_measures_never_pass_40()
    {
        var (first, second) = await SeedUsersAsync();
        var mine = await CreateGameAsync(first, "Invented Rush");
        var theirs = await CreateGameAsync(second, "Invented Rush");
        var kinds = new[] { "Kills", "Deaths", "Jumps", "Shots" };

        for (var round = 0; round < 2; round++)
        {
            var responses = await Task.WhenAll(kinds.Select((kind, index) =>
                UploadAsync(index % 2 == 0 ? first : second, index % 2 == 0 ? mine : theirs, Counters(1, kind))));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        }

        Assert.Equal(40, (await SaveMeasuresOfSetAsync()).Count);
    }

    private static byte[] Counters(long value, params string[] kinds) => Utf8("{" + string.Join(',', kinds.SelectMany(kind =>
        CounterVocabulary.Qualifiers.Select(qualifier => $"\"{(qualifier == "player" ? "players" : qualifier)}{kind}\":{value}"))) + "}");

    /// <summary>The save measures of the only set of save achievements in the test.</summary>
    private async Task<List<string>> SaveMeasuresOfSetAsync()
    {
        await using var context = CreateContext();
        var key = await context.LibraryEntries.OrderByDescending(entry => entry.Id).Select(entry => entry.GameKey).FirstAsync(entry => entry != null, Token);
        return await context.GameAchievements.Where(goal => goal.GameKey == key && goal.Metric != "hours" && goal.Metric != "steam")
            .Select(goal => goal.Metric).Distinct().OrderBy(metric => metric).ToListAsync(Token);
    }

    private async Task RereadAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
    }

    private async Task<string> GetTextAsync(User user, string uri)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, uri, user);
        var response = await Client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Token);
    }

    private async Task<List<JsonElement>> AchievementsAsync(User user, int game) =>
        JsonDocument.Parse(await GetTextAsync(user, $"/api/library/{game}/achievements")).RootElement.GetProperty("items").EnumerateArray().ToList();

    private async Task<HttpResponseMessage> UploadAsync(User user, int game, byte[] content)
    {
        Assert.True(content.Length <= GameSphereApiFactory.MaxSaveBytes, $"{content.Length} bytes");
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", "game.sav" } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<int> CreateGameAsync(User user, string title)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title });
        var body = await (await Client.SendAsync(request, Token)).Content.ReadFromJsonAsync<JsonElement>(Token);
        return body.GetProperty("id").GetInt32();
    }

    private sealed class Messages : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> All { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            All.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }
}
