#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

public sealed class AutomaticAchievementTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private readonly Messages _messages = new();

    public AutomaticAchievementTests(PostgreSqlFixture database) : base(database)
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
    public async Task Ten_known_counters_create_one_shared_set_and_no_name_leaves_the_save()
    {
        var (first, second) = await SeedUsersAsync();
        var game = await CreateGameAsync(first, "Invented Quest");

        var upload = await UploadAsync(first, game, Utf8(Json));
        var text = await upload.Content.ReadAsStringAsync(Token);
        var mine = await AchievementsAsync(first, game);
        var otherGame = await CreateGameAsync(second, "Invented Quest!");
        var theirs = await AchievementsAsync(second, otherGame);

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal(Expected.Select(metric => metric.Key).Order(), Metrics(mine));
        Assert.Equal(Definitions(mine), Definitions(theirs));
        Assert.All(theirs, item => Assert.NotEqual("done", item.GetProperty("state").GetString()));
        await UploadAsync(second, otherGame, Utf8(Ini));
        Assert.Equal(Definitions(mine), Definitions(await AchievementsAsync(second, otherGame)));
        await UploadAsync(second, otherGame, Utf8("""{"kills":1,"parries":2}"""));
        var larger = Definitions(await AchievementsAsync(second, otherGame));
        Assert.Subset(larger.ToHashSet(), Definitions(mine).ToHashSet());
        Assert.Contains(larger, definition => definition.Item1 == "auto:blocks");

        await using var context = CreateContext();
        var stored = JsonSerializer.Serialize(new
        {
            Keys = await context.SaveMetrics.Select(metric => metric.Key).ToListAsync(Token),
            Goals = await context.GameAchievements.Select(goal => goal.GameKey + goal.Metric).ToListAsync(Token),
        });
        foreach (var output in new[] { text, stored, string.Join('\n', _messages.All), JsonSerializer.Serialize(mine) })
        {
            Assert.DoesNotContain(PlayerName, output, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Stored_save_without_a_reader_is_read_again_and_earns_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Quest Again");
        await UploadAsync(owner, game, Utf8(Xml));
        await using var context = CreateContext();
        await context.EarnedAchievements.ExecuteDeleteAsync(Token);
        await context.SaveMetrics.ExecuteDeleteAsync(Token);
        await context.SaveFiles.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReaderId, (string?)null)
            .SetProperty(save => save.ReadRevision, SaveReaderCatalog.Revision - 1), Token);

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
        }

        Assert.Equal("auto", await context.SaveFiles.AsNoTracking().Select(save => save.ReaderId).SingleAsync(Token));
        Assert.Contains(await AchievementsAsync(owner, game), item => item.GetProperty("state").GetString() == "done");
    }

    [Fact]
    public async Task Game_without_its_own_reader_never_passes_40_save_measures()
    {
        var (first, second) = await SeedUsersAsync();
        var games = new[] { (first, await CreateGameAsync(first, "Invented Crowd")), (second, await CreateGameAsync(second, "Invented Crowd")) };
        var kills = Utf8("{" + string.Join(',', CounterVocabulary.Qualifiers.Select(qualifier => $"\"{qualifier}Kills\":1")) + "}");
        var deaths = Utf8("{" + string.Join(',', CounterVocabulary.Qualifiers.Select(qualifier => $"\"{qualifier}Deaths\":1")) + "}");

        var responses = await Task.WhenAll(UploadAsync(games[0].Item1, games[0].Item2, kills), UploadAsync(games[1].Item1, games[1].Item2, deaths));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var metrics = Metrics(await AchievementsAsync(first, games[0].Item2)).Where(metric => metric != "hours").ToList();
        Assert.Equal(40, metrics.Count);
        await UploadAsync(first, games[0].Item2, Utf8("""{"jumps":5}"""));
        Assert.Equal(metrics, Metrics(await AchievementsAsync(first, games[0].Item2)).Where(metric => metric != "hours"));
    }

    [Fact]
    public async Task Rereading_that_finds_nothing_keeps_what_was_read_before()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Invented Heavy");
        await UploadAsync(owner, game, Utf8("""{"kills":3}"""));
        await using var context = CreateContext();
        // More values than the limit, so that the new reading gives nothing.
        var heavy = Utf8("{\"kills\":3,\"x\":[" + string.Join(',', Enumerable.Repeat("0", 210_000)) + "]}");
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);
        var key = await saves.Select(save => save.StorageKey).SingleAsync(Token);
        using (var scope = Services.CreateScope())
        {
            var storage = scope.ServiceProvider.GetRequiredService<ISaveStorage>();
            storage.Delete(key);
            await storage.WriteAsync(key, new MemoryStream(heavy), Token);
            await saves.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, SaveReaderCatalog.Revision - 1), Token);
            await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
        }

        var save = await saves.AsNoTracking().Include(candidate => candidate.Metrics).SingleAsync(Token);
        Assert.Equal(("auto", SaveReaderCatalog.Revision), (save.ReaderId, save.ReadRevision));
        Assert.Equal([("mobs", 3L)], save.Metrics.Select(metric => (metric.Key, metric.Value)));
    }

    private static IEnumerable<string> Metrics(IEnumerable<JsonElement> items) =>
        items.Select(item => item.GetProperty("metric").GetString()!).Where(metric => metric != "hours").Distinct().Order();

    private static List<(string, long)> Definitions(IEnumerable<JsonElement> items) => items
        .Select(item => (item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64()))
        .Where(item => item.Item1 != "hours").ToList();

    private async Task<List<JsonElement>> AchievementsAsync(User user, int game)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, $"/api/library/{game}/achievements", user);
        var body = await (await Client.SendAsync(request, Token)).Content.ReadFromJsonAsync<JsonElement>(Token);
        return body.GetProperty("items").EnumerateArray().ToList();
    }

    private async Task<HttpResponseMessage> UploadAsync(User user, int game, byte[] content)
    {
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
