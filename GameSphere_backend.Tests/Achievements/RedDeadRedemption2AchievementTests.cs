#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using GameSphere_backend.Tests.Saves;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class RedDeadRedemption2AchievementTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const int Statistics = 266;
    private const int Completion = 10;

    private readonly RecordingLogs _logs = new();

    public RedDeadRedemption2AchievementTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        // These tests run the work of a start themselves, so the one of the application must not run at the same time.
        services.Remove(services.Single(service => service.ImplementationType == typeof(SaveRereadingWorker)));
        services.Remove(services.Single(service => service.ImplementationType == typeof(HourAchievementsWorker)));
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Reading_with_the_key_keeps_hours_Steam_and_completion()
    {
        const int appId = 1174180;
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        await using var context = CreateContext();
        var steam = new GameAchievement
        {
            GameKey = SteamAchievementSets.KeyOf(appId), Metric = SteamAchievementSets.Metric, Tier = 1, Target = 1,
            Difficulty = AchievementDifficulty.Hard,
        };
        context.SteamAchievements.Add(new SteamAchievement
        {
            GameAchievement = steam, AppId = appId, ApiName = "INVENTED", NamePt = "Inventada", NameEn = "Invented", Percent = 12,
        });
        var entry = await context.LibraryEntries.Include(candidate => candidate.PlayTimes).SingleAsync(candidate => candidate.Id == game, Token);
        // Official achievements only show for who linked an account.
        context.SteamAccounts.Add(new SteamAccount { UserId = user.Id, SteamId = "76561197960287930", LinkedAt = DateTime.UtcNow });
        entry.SteamAppId = appId;
        entry.SetPlayTime(PlayTimeSource.Steam, 6000, DateTime.UtcNow);
        entry.SelectedPlayTimeSource = PlayTimeSource.Steam;
        await context.SaveChangesAsync(Token);
        context.EarnedAchievements.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievementId = steam.Id, EarnedAt = DateTime.UtcNow });
        await context.SaveChangesAsync(Token);
        var before = await OldItemsAsync();
        var hours = await HoursAsync();

        SetKey(RedDeadRedemption2Samples.KeyText);
        await RereadAsync();

        Assert.Equal(before, await OldItemsAsync());
        Assert.Equal(hours, await HoursAsync());
        Assert.Contains(before, item => item.Contains("\"steam\"", StringComparison.Ordinal));
        Assert.Contains(before, item => item.Contains("\"completion\"", StringComparison.Ordinal));
        Assert.Equal(Statistics + Completion + 1, (await ItemsAsync(user, game)).Count);

        async Task<List<string>> OldItemsAsync()
        {
            var response = await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/library/{game}/achievements", user), Token);
            var achievements = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
            return achievements.GetProperty("items").EnumerateArray()
                .Where(item => !item.GetProperty("metric").GetString()!.StartsWith("rdr2", StringComparison.Ordinal))
                .Select(item => item.GetRawText()).ToList();
        }

        async Task<List<(PlayTimeSource, int, DateTime)>> HoursAsync()
        {
            await using var fresh = CreateContext();
            return (await fresh.PlayTimeRecords.Where(record => record.LibraryEntryId == game).ToListAsync(Token))
                .Select(record => (record.Source, record.Minutes, record.RecordedAt)).ToList();
        }
    }

    [Fact]
    public async Task Only_the_numbers_are_stored_and_an_older_save_takes_nothing()
    {
        var (user, _) = await StartAsync();
        SetKey(RedDeadRedemption2Samples.KeyText);
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        await using var context = CreateContext();
        var stored = await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game)
            .ToDictionaryAsync(metric => metric.Key, metric => metric.Value, Token);
        var done = Done(await ItemsAsync(user, game));

        await UploadAsync(user, game, RedDeadRedemption2Samples.Save(
            "Road (1.0%)", [RedDeadRedemption2Samples.Float("total_progress_made", 1f), RedDeadRedemption2Samples.Int("headshots", 0)], []));

        Assert.Equal(
            RedDeadRedemption2Samples.EverythingMetrics.OrderBy(metric => metric.Key), stored.OrderBy(metric => metric.Key));
        Assert.NotEmpty(done);
        Assert.Equal(done, Done(await ItemsAsync(user, game)));

        static List<int> Done(List<JsonElement> items) => items.Where(item => item.GetProperty("state").GetString() == "done")
            .Select(item => item.GetProperty("id").GetInt32()).ToList();
    }

    [Fact]
    public async Task Key_is_not_in_the_logs_nor_in_the_responses()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        SetKey(RedDeadRedemption2Samples.KeyText);
        await RereadAsync();
        var responses = new List<string> { (await UploadAsync(user, game, RedDeadRedemption2Samples.Full())).GetRawText() };

        foreach (var path in new[] { $"/api/library/{game}", $"/api/library/{game}/saves", $"/api/library/{game}/achievements" })
        {
            var response = await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, path, user), Token);
            response.EnsureSuccessStatusCode();
            responses.Add(await response.Content.ReadAsStringAsync(Token));
        }

        Assert.NotEmpty(_logs.Messages);
        Assert.All(responses.Concat(_logs.Messages), text =>
            Assert.DoesNotContain(RedDeadRedemption2Samples.KeyText, text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Badly_written_key_of_the_settings_does_not_stop_the_start_and_is_warned_without_showing_it()
    {
        var written = RedDeadRedemption2Samples.KeyText[..63] + "Z";
        var logs = new RecordingLogs();
        await using var application = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Saves:RedDeadRedemption2:Key", written);
            builder.ConfigureTestServices(services =>
            {
                ConfigureServices(services);
                services.AddSingleton<ILoggerProvider>(logs);
            });
        });

        using var client = application.CreateClient();

        Assert.Contains(logs.Messages, message => message.Contains("RedDeadRedemption2:Key", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Messages, message => message.Contains(written[..32], StringComparison.OrdinalIgnoreCase));
    }

    private sealed class RecordingLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task First_save_creates_the_achievements_that_the_next_user_sees_without_a_save()
    {
        var (first, second) = await StartAsync();
        SetKey(RedDeadRedemption2Samples.KeyText);
        var game = await CreateGameAsync(first);

        var upload = await UploadAsync(first, game, RedDeadRedemption2Samples.Full());
        var mine = await ItemsAsync(first, game);
        var theirs = await ItemsAsync(second, await CreateGameAsync(second));

        Assert.Equal(Statistics + Completion, mine.Count);
        Assert.Equal(mine.Select(Definition), theirs.Select(Definition));
        Assert.All(theirs, item => Assert.Equal("locked", item.GetProperty("state").GetString()));
        Assert.Contains(mine, item => item.GetProperty("metric").GetString() == "rdr2Kills" && item.GetProperty("state").GetString() == "done");
        Assert.DoesNotContain(RedDeadRedemption2Samples.KeyText, upload.GetRawText());
    }

    [Fact]
    public async Task Save_stored_without_the_key_is_read_once_when_the_key_arrives()
    {
        var (user, _) = await StartAsync();
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        await using var context = CreateContext();
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);
        Assert.Equal(Completion, (await ItemsAsync(user, game)).Count);

        // A start without the key changes nothing.
        await RereadAsync();
        Assert.Equal(Completion, (await ItemsAsync(user, game)).Count);
        Assert.True(await saves.Select(save => save.ReadRevision).SingleAsync(Token) < SaveReaderCatalog.Revision);

        SetKey(RedDeadRedemption2Samples.KeyText);
        await RereadAsync();

        Assert.Equal(Statistics + Completion, (await ItemsAsync(user, game)).Count);
        Assert.Equal(SaveReaderCatalog.Revision, await saves.Select(save => save.ReadRevision).SingleAsync(Token));

        var metrics = context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game);
        await metrics.ExecuteUpdateAsync(set => set.SetProperty(metric => metric.Value, 1), Token);
        await RereadAsync();
        Assert.All(await metrics.Select(metric => metric.Value).ToListAsync(Token), value => Assert.Equal(1, value));
    }

    [Fact]
    public async Task Save_of_a_wrong_key_waits_for_the_right_one()
    {
        var (user, _) = await StartAsync();
        SetKey(new string('F', 64));
        var game = await CreateGameAsync(user);

        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());

        await using var context = CreateContext();
        Assert.True(await context.SaveFiles.Where(save => save.LibraryEntryId == game)
            .Select(save => save.ReadRevision).SingleAsync(Token) < SaveReaderCatalog.Revision);
    }

    [Fact]
    public async Task Achievements_are_earned_once_when_the_wrong_key_is_corrected()
    {
        var (user, _) = await StartAsync();
        SetKey(new string('F', 64));
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        await RereadAsync();
        Assert.Equal(Completion, (await ItemsAsync(user, game)).Count);
        await using var context = CreateContext();
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);

        SetKey(RedDeadRedemption2Samples.KeyText);
        await RereadAsync();
        var earned = await EarnedAsync();
        await saves.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);
        await RereadAsync();

        var items = await ItemsAsync(user, game);
        Assert.Equal(Statistics + Completion, items.Count);
        Assert.Contains(items, item =>
            item.GetProperty("metric").GetString() == "rdr2Kills" && item.GetProperty("state").GetString() == "done");
        Assert.Equal(earned, await EarnedAsync());
        Assert.Equal(earned.Count, earned.Select(achievement => achievement.Id).Distinct().Count());

        async Task<List<(int Id, DateTime At)>> EarnedAsync()
        {
            await using var fresh = CreateContext();
            return (await fresh.EarnedAchievements.Where(achievement => achievement.LibraryEntryId == game)
                    .OrderBy(achievement => achievement.GameAchievementId).ToListAsync(Token))
                .Select(achievement => (achievement.GameAchievementId, achievement.EarnedAt)).ToList();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF")]
    public async Task Reading_again_without_the_key_keeps_what_was_read(string key)
    {
        var (user, _) = await StartAsync();
        SetKey(RedDeadRedemption2Samples.KeyText);
        var game = await CreateGameAsync(user);
        await UploadAsync(user, game, RedDeadRedemption2Samples.Full());
        await using var context = CreateContext();
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);
        await saves.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 1), Token);

        SetKey(key);
        await RereadAsync();

        var stored = await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game)
            .ToDictionaryAsync(metric => metric.Key, metric => metric.Value, Token);
        Assert.Equal(
            RedDeadRedemption2Samples.EverythingMetrics.OrderBy(metric => metric.Key), stored.OrderBy(metric => metric.Key));
        Assert.Equal(1, await saves.Select(save => save.ReadRevision).SingleAsync(Token));
    }

    [Fact]
    public async Task Set_that_only_had_the_completion_receives_the_statistics_without_changing()
    {
        var (first, second) = await StartAsync();
        var game = await CreateGameAsync(first);
        await UploadAsync(first, game, RedDeadRedemption2Samples.Full());
        var before = (await ItemsAsync(first, game)).Select(Definition).ToList();
        SetKey(RedDeadRedemption2Samples.KeyText);
        var other = await CreateGameAsync(second);

        await UploadAsync(second, other, RedDeadRedemption2Samples.Full());

        var after = (await ItemsAsync(second, other)).Select(Definition).ToList();
        Assert.Equal(Completion, before.Count);
        Assert.Equal(Statistics + Completion, after.Count);
        Assert.Subset(after.ToHashSet(), before.ToHashSet());
    }

    private void SetKey(string key) => Services.GetRequiredService<IOptions<RedDeadRedemption2Options>>().Value.Key = key;

    private async Task RereadAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
    }

    // Sets are shared by every user, so each test starts without them.
    private async Task<(User First, User Second)> StartAsync()
    {
        await using var context = CreateContext();
        await context.GameAchievements.ExecuteDeleteAsync(Token);
        await context.SaveFiles.ExecuteDeleteAsync(Token);
        return await SeedUsersAsync();
    }

    private static (int, string, long, string) Definition(JsonElement item) => (
        item.GetProperty("id").GetInt32(), item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64(),
        item.GetProperty("difficulty").GetString()!);

    private async Task<List<JsonElement>> ItemsAsync(User user, int game)
    {
        var response = await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/library/{game}/achievements", user), Token);
        var achievements = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        return achievements.GetProperty("items").EnumerateArray().Where(item => item.GetProperty("metric").GetString() != "hours").ToList();
    }

    private async Task<JsonElement> UploadAsync(User user, int game, byte[] content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", "SRDR30001" } };
        var response = await Client.SendAsync(request, Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private async Task<int> CreateGameAsync(User user)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title = "Red Dead Redemption 2" });
        var response = await Client.SendAsync(request, Token);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetInt32();
    }
}
