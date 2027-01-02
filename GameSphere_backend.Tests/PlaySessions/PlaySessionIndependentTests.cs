#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.PlaySessions;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Features.StoreHours;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.PlaySessions;

/// <summary>Criteria 93 to 97, derived from the plan: the same time never counts twice.</summary>
public sealed class PlaySessionIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int AppId = 504230;
    private const int Seeds = 40;

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    private void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    // ---------------------------------------------------------------- model

    private enum Delivery
    {
        Online,
        // Kept in the PC and sent later, one by one, in any order and sometimes more than once.
        AnyOrder,
        // Kept and sent later in the order they were made.
        InOrder,
        // Sent later, but always with the total that the session has at the time of sending.
        NewestTotal,
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task Model_online_reports_never_pass_the_truth(bool steam, bool typed, bool unlinks) =>
        // Without typed hours or unlinking, the hours must also be exactly the truth. With Steam, which can be behind
        // for a while, they must be so once Steam has all the time.
        await RunModelAsync(Delivery.Online, steam, typed, unlinks, exact: !typed && !unlinks);

    [Theory]
    [InlineData(Delivery.AnyOrder, false, false, false)]
    [InlineData(Delivery.NewestTotal, true, false, false)]
    [InlineData(Delivery.InOrder, true, false, false)]
    [InlineData(Delivery.AnyOrder, true, false, false)]
    [InlineData(Delivery.InOrder, false, true, false)]
    [InlineData(Delivery.NewestTotal, false, true, false)]
    [InlineData(Delivery.AnyOrder, true, false, true)]
    public async Task Model_late_reports_never_pass_the_truth(object delivery, bool steam, bool typed, bool unlinks) =>
        await RunModelAsync((Delivery)delivery, steam, typed, unlinks, exact: false);

    [Theory]
    [InlineData(Delivery.Online, false, false)]
    [InlineData(Delivery.Online, true, false)]
    [InlineData(Delivery.InOrder, false, false)]
    [InlineData(Delivery.InOrder, true, false)]
    [InlineData(Delivery.AnyOrder, false, false)]
    [InlineData(Delivery.NewestTotal, false, true)]
    public async Task Model_with_epic_totals_and_removals_never_passes_the_truth(object delivery, bool typed, bool steam) =>
        await RunModelAsync((Delivery)delivery, steam, typed, unlinks: false, exact: false, epic: true);

    private sealed class Session
    {
        public required Guid Key;
        public required DateTime Start;
        public int Minutes;
    }

    private async Task RunModelAsync(Delivery delivery, bool steam, bool typed, bool unlinks, bool exact, bool epic = false)
    {
        var failures = new List<string>();
        for (var seed = 1; seed <= Seeds; seed++)
        {
            if (await RunSeedAsync(seed, delivery, steam, typed, unlinks, exact, epic) is { } failure)
            {
                failures.Add(failure);
            }
        }

        // The shortest story is the easiest to read.
        Assert.True(failures.Count == 0, $"{failures.Count} of {Seeds} seeds failed. Shortest:\n{failures.MinBy(text => text.Length)}");
    }

    private async Task<string?> RunSeedAsync(int seed, Delivery delivery, bool steam, bool typed, bool unlinks, bool exact, bool epic)
    {
        var random = new Random(seed);
        var trace = new List<string> { $"seed {seed}" };
        Steam.Games = [];
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        var history = steam ? random.Next(0, 3) * 500 : 0;
        var played = 0;
        var steamSaw = 0;
        var isLinked = false;
        // What the hours of the app can be at most: the truth, or what was typed plus what was played after.
        var typedBase = history;
        var playedAtTyping = 0;
        var queue = new List<(Session Session, int Minutes)>();
        var hasTyped = false;

        async Task LinkAsync()
        {
            await using var context = CreateContext();
            context.SteamAccounts.Add(new SteamAccount { UserId = owner.Id, SteamId = SteamId, LinkedAt = Now });
            await context.SaveChangesAsync(Token);
            isLinked = true;
        }

        async Task SyncAsync(bool isComplete = false)
        {
            steamSaw = isComplete ? played : random.Next(steamSaw, played + 1);
            Steam.Games = [(AppId, "Celeste", history + steamSaw)];
            await StoreAsync(async () =>
                Assert.True(await ServiceAsync<SteamService, bool>(async service => (await service.SyncAsync(owner.Id, Token)).Success)));
            trace.Add($"steam reads {history + steamSaw} (truth {history + played})");
        }

        // In a game with typed hours, no total of a store changes the hours that count, unless a store was chosen.
        async Task StoreAsync(Func<Task> read)
        {
            var before = await HoursAsync(game);
            await read();
            if (hasTyped && before.Selected is PlayTimeSource.Manual or PlayTimeSource.File or PlayTimeSource.Pc)
            {
                var after = await HoursAsync(game);
                Assert.True(
                    after.Selected == before.Selected && after.Sources[after.Selected!.Value] == before.Sources[before.Selected.Value],
                    string.Join("\n  ", trace) + $"\n  => {Show(before)} became {Show(after)}");
            }
        }

        async Task<string?> CheckAsync()
        {
            var (selected, sources) = await HoursAsync(game);
            var bound = typedBase + played - playedAtTyping;
            // Nobody chooses a store here, so typed hours are never left for one.
            if (hasTyped && selected is PlayTimeSource.Steam or PlayTimeSource.Epic)
            {
                return string.Join("\n  ", trace) + $"\n  => {selected} is chosen over typed hours";
            }

            // The total of Epic is shown as it is, so what was really played is its limit.
            if (selected == PlayTimeSource.Epic)
            {
                bound = history + played;
            }

            if (selected is PlayTimeSource.Pc or PlayTimeSource.Epic && sources.GetValueOrDefault(selected.Value) > bound)
            {
                return string.Join("\n  ", trace) + $"\n  => {selected} hours {sources[selected.Value]}, at most {bound}";
            }

            return null;
        }

        async Task<string?> SendOneAsync(Session session, int minutes)
        {
            var success = await ServiceAsync<PlaySessionService, bool>(async service =>
                (await service.ReportAsync(owner.Id, game, session.Key, session.Start, minutes, Token)).Success);
            Assert.True(success);
            trace.Add($"report {session.Key.ToString()[..4]} {minutes} min -> {Show(await HoursAsync(game))}");
            return await CheckAsync();
        }

        async Task<string?> FlushSomeAsync(int count)
        {
            for (var sent = 0; sent < count && queue.Count > 0; sent++)
            {
                var index = delivery == Delivery.AnyOrder ? random.Next(queue.Count) : 0;
                var (session, minutes) = queue[index];
                if (random.Next(5) != 0)
                {
                    queue.RemoveAt(index);
                }

                if (await SendOneAsync(session, delivery == Delivery.NewestTotal ? session.Minutes : minutes) is { } failure)
                {
                    return failure;
                }
            }

            return null;
        }

        async Task<string?> ReportedAsync(Session session)
        {
            if (delivery == Delivery.Online)
            {
                return await SendOneAsync(session, session.Minutes);
            }

            queue.Add((session, session.Minutes));
            trace.Add($"kept {session.Key.ToString()[..4]} {session.Minutes} min");
            return random.Next(3) == 0 ? await FlushSomeAsync(random.Next(1, 4)) : null;
        }

        async Task EventAsync()
        {
            if (steam && random.Next(3) == 0)
            {
                if (!isLinked)
                {
                    await LinkAsync();
                }

                await SyncAsync();
            }

            if (unlinks && isLinked && random.Next(8) == 0)
            {
                await ServiceAsync<SteamService, bool>(async service =>
                {
                    await service.UnlinkAsync(owner.Id, Token);
                    return true;
                });
                isLinked = false;
                trace.Add($"unlink -> {Show(await HoursAsync(game))}");
            }

            if (epic && random.Next(3) == 0)
            {
                // Epic can be behind, and never has more than what was really played.
                var total = history + random.Next(0, played + 1);
                await StoreAsync(async () => Assert.True(await ServiceAsync<StoreHoursService, bool>(async service =>
                    (await service.SetAsync(owner.Id, game, HoursStore.Epic, total, Token)).Success)));
                trace.Add($"epic reads {total} (truth {history + played}) -> {Show(await HoursAsync(game))}");
            }

            if (epic && random.Next(10) == 0)
            {
                await ServiceAsync<StoreHoursService, bool>(async service =>
                {
                    await service.RemoveEpicAsync(owner.Id, Token);
                    return true;
                });
                trace.Add($"epic removed -> {Show(await HoursAsync(game))}");
            }

            if (typed && random.Next(6) == 0)
            {
                var truth = history + played;
                typedBase = random.Next(2) == 0 ? truth : random.Next(0, truth + 1);
                playedAtTyping = played;
                Wait(1);
                Assert.True(await ServiceAsync<PlayTimeService, bool>(async service =>
                    (await service.SetAsync(owner.Id, game, typedBase, null, Token)).Success));
                hasTyped = true;
                Wait(1);
                trace.Add($"typed {typedBase} (truth {truth})");
            }
        }

        if (steam)
        {
            await LinkAsync();
            await SyncAsync();
            Wait(1);
        }

        for (var count = random.Next(2, 5); count > 0; count--)
        {
            await EventAsync();
            Wait(random.Next(1, 20));
            var session = new Session { Key = Guid.NewGuid(), Start = Now };
            trace.Add($"open {session.Key.ToString()[..4]}");
            if (await ReportedAsync(session) is { } first)
            {
                return first;
            }

            for (var beats = random.Next(1, 4); beats > 0; beats--)
            {
                var minutes = random.Next(5, 30);
                Wait(minutes);
                played += minutes;
                session.Minutes += minutes;
                trace.Add($"plays {minutes} (truth {history + played})");
                await EventAsync();
                if (await CheckAsync() is { } during)
                {
                    return during;
                }

                if (await ReportedAsync(session) is { } beat)
                {
                    return beat;
                }
            }

            if (exact)
            {
                if (steam)
                {
                    await SyncAsync(isComplete: true);
                }

                var (selected, sources) = await HoursAsync(game);
                var shown = sources.GetValueOrDefault(selected!.Value);
                if (shown != history + played)
                {
                    return string.Join("\n  ", trace) + $"\n  => shown {shown}, truth {history + played}";
                }
            }
        }

        // Everything that was kept arrives, in the end.
        for (var rounds = 0; queue.Count > 0 && rounds < 100; rounds++)
        {
            if (await FlushSomeAsync(1) is { } late)
            {
                return late;
            }
        }

        return null;
    }

    private async Task<TResult> ServiceAsync<TService, TResult>(Func<TService, Task<TResult>> use) where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task<(PlayTimeSource? Selected, Dictionary<PlayTimeSource, int> Sources)> HoursAsync(int game)
    {
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.AsNoTracking().Include(found => found.PlayTimes).SingleAsync(found => found.Id == game, Token);
        return (entry.SelectedPlayTimeSource, entry.PlayTimes.ToDictionary(record => record.Source, record => record.Minutes));
    }

    private static string Show((PlayTimeSource? Selected, Dictionary<PlayTimeSource, int> Sources) hours) =>
        $"{hours.Selected}: {string.Join(", ", hours.Sources.OrderBy(source => source.Key).Select(source => $"{source.Key} {source.Value}"))}";

    // ---------------------------------------------------------------- chosen cases

    [Fact]
    public async Task A_delayed_opening_report_after_a_steam_reading_does_not_count_twice()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        Wait(30);
        // Steam already has the 30 minutes. The report made at the start only arrives now.
        await SyncSteamAsync(owner, 1030);
        await ReportAsync(key, game, session, start, 0);
        Wait(10);

        var answer = await ReportAsync(key, game, session, start, 40);

        Assert.InRange(Shown(answer), 1000, 1040);
    }

    [Fact]
    public async Task A_delayed_opening_report_after_typed_hours_does_not_count_twice()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now;
        Wait(30);
        // The person types a number that already has the 30 minutes. The report made at the start only arrives now.
        await TypeAsync(owner, game, 500);
        Wait(1);
        await ReportAsync(key, game, session, start, 0);

        var answer = await ReportAsync(key, game, session, start, 30);

        Assert.InRange(Shown(answer), 0, 500);
    }

    [Fact]
    public async Task A_late_session_that_typed_hours_already_have_is_not_added_after_another_one()
    {
        var (owner, game, key) = await ArrangeAsync();
        var early = Now;
        Wait(60);
        // The person types the 60 minutes before the PC could send them.
        await TypeAsync(owner, game, 60);
        Wait(1);
        var next = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, next, start, 0);
        Wait(10);
        await ReportAsync(key, game, next, start, 10);

        var answer = await ReportAsync(key, game, Guid.NewGuid(), early, 60);

        Assert.InRange(Shown(answer), 0, 70);
    }

    [Fact]
    public async Task A_late_report_of_an_older_session_after_a_downward_correction_adds_nothing_old()
    {
        var (owner, game, key) = await ArrangeAsync();
        var old = Guid.NewGuid();
        var start = Now.AddMinutes(-300);
        await ReportAsync(key, game, old, start, 100);
        Wait(1);
        await TypeAsync(owner, game, 20);
        Wait(1);

        Assert.Equal(20, Shown(await ReportAsync(key, game, old, start, 200)));
    }

    [Fact]
    public async Task Choosing_the_typed_hours_and_then_steam_again_keeps_the_choice()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        // The app already has hours of this game, and typed hours end up chosen over them.
        await ReportAsync(key, game, Guid.NewGuid(), Now, 0);
        await TypeAsync(owner, game, 100);
        Wait(1);
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source = "steam" });
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(20);

        var answer = await ReportAsync(key, game, session, start, 20);

        Assert.Equal("steam", answer.GetProperty("playTime").GetProperty("selectedSource").GetString());
        // Not shown, because Steam is chosen: the app goes on from the last hours that were typed.
        Assert.Equal(1000, Shown(answer));
        Assert.Equal(120, Source(answer, "pc"));
    }

    [Fact]
    public async Task The_first_link_after_an_import_does_not_add_the_imported_time_again()
    {
        var (owner, _, key) = await ArrangeAsync();
        var imported = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, "/api/library/installed/import",
            new { games = new[] { new { title = "Hades", steamAppId = AppId, minutes = 300 } } }));
        var hades = imported[0].GetProperty("gameId").GetInt32();
        Steam.Games = [(AppId, "Hades", 320)];
        await LinkSteamAsync(owner);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        var stored = await GameAsync(owner, hades);

        Assert.Equal(320, Shown(stored));
        Assert.Equal(320, Source(stored, "pc"));
    }

    [Fact]
    public async Task Linking_another_steam_account_starts_from_its_hours_without_adding_the_sessions_to_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SyncSteamAsync(owner, 1000);
        Wait(1);
        var session = Guid.NewGuid();
        var start = Now;
        await ReportAsync(key, game, session, start, 0);
        Wait(30);
        await ReportAsync(key, game, session, start, 30);

        Steam.Games = [(AppId, "Celeste", 500)];
        await LinkSteamAsync(owner);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        var relinked = await GameAsync(owner, game);

        Assert.Equal(500, Source(relinked, "pc"));
        Assert.Equal(500, Source(relinked, "steam"));
        Wait(10);
        // One minute less at most, because parts of a minute count as already included.
        Assert.InRange(Source(await ReportAsync(key, game, session, start, 40), "pc"), 509, 510);
    }

    [Fact]
    public async Task Removing_the_game_removes_its_sessions()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReportAsync(key, game, Guid.NewGuid(), Now, 0);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}")).StatusCode);

        await using var context = CreateContext();
        Assert.False(await context.PlaySessions.AnyAsync(found => found.LibraryEntryId == game, Token));
    }

    [Fact]
    public async Task The_same_new_session_at_once_with_different_totals_counts_the_largest_and_wins_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        var session = Guid.NewGuid();
        var start = Now.AddMinutes(-700);

        var responses = await Task.WhenAll(new[] { 600, 5, 600, 300, 600, 0 }
            .Select(minutes => AsDeviceAsync(key, HttpMethod.Put, Path(game, session), new { startedAt = start, minutes })));

        var unlocked = 0;
        foreach (var response in responses)
        {
            unlocked += (await ReadAsync(response)).GetProperty("unlocked").GetArrayLength();
        }

        var stored = await GameAsync(owner, game);
        Assert.Equal(600, Shown(stored));
        await using var context = CreateContext();
        Assert.Equal(1, await context.PlaySessions.CountAsync(found => found.LibraryEntryId == game, Token));
        Assert.Equal(await context.EarnedAchievements.CountAsync(found => found.LibraryEntryId == game, Token), unlocked);
    }

    [Fact]
    public async Task The_limit_of_reports_is_of_each_person()
    {
        var (owner, other) = await SeedUsersAsync();
        var mine = await CreateGameAsync(owner, "Celeste");
        var theirs = await CreateGameAsync(other, "Celeste");
        var first = await PairAsync(owner, "First");
        var second = await PairAsync(owner, "Second");
        var foreign = await PairAsync(other);
        var session = Guid.NewGuid();
        var body = new { startedAt = Now, minutes = 0 };
        for (var request = 0; request < 60; request++)
        {
            Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(first, HttpMethod.Put, Path(mine, session), body)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await AsDeviceAsync(second, HttpMethod.Put, Path(mine, session), body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(foreign, HttpMethod.Put, Path(theirs, Guid.NewGuid()), body)).StatusCode);
    }

    // ---------------------------------------------------------------- helpers

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        return (owner, game, await PairAsync(owner));
    }

    private static string Path(int game, Guid session) => $"/api/library/{game}/sessions/{session}";

    private async Task<JsonElement> ReportAsync(string key, int game, Guid session, DateTime startedAt, int minutes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, Path(game, session), new { startedAt, minutes }));

    private async Task TypeAsync(User user, int game, int minutes) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes }));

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

    private static int Shown(JsonElement answer) => answer.GetProperty("playTime").GetProperty("minutes").GetInt32();

    private static int Source(JsonElement answer, string name) => answer.GetProperty("playTime").GetProperty("sources").EnumerateArray()
        .Single(source => source.GetProperty("source").GetString() == name).GetProperty("minutes").GetInt32();
}
