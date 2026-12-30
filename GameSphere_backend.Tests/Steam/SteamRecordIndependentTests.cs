using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

/// <summary>Cases taken from the contract of PR 8A, parts A to C. Every name is made up.</summary>
public sealed class SteamRecordIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Title = "Invented Quest";
    private const long Unlocked = 1_600_000_000;
    private static readonly string[] All = ["a", "b", "secret"];
    private static int _last = 700_000;
    private readonly int _catalogId = Interlocked.Add(ref _last, 10);

    private int App => _catalogId + 1;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        base.ConfigureServices(services);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Random_orders_of_events_match_a_simple_model(int seed)
    {
        var (owner, game, key) = await ArrangeAsync();
        var hours = (await GameAsync(owner, game)).GetProperty("progress").GetProperty("total").GetInt32();
        var random = new Random(seed);
        var (linked, numbered, proof) = (false, false, false);
        bool? inAccount = null;
        var earned = new Dictionary<string, string>();
        var history = new List<string>();
        for (var step = 0; step < 14; step++)
        {
            var op = random.Next(8);
            Clock.Advance(TimeSpan.FromMinutes(20));
            if (op <= 2)
            {
                string[] sent = [.. All.Where(_ => random.Next(3) == 0)];
                history.Add($"send[{string.Join(',', sent)}]");
                await ReadAsync(await PutAsync(key, game, Record(sent)));
                if (!numbered)
                {
                    (numbered, inAccount) = (true, null);
                }

                proof |= sent.Length > 0;
                foreach (var name in sent)
                {
                    earned.TryAdd(name, "app");
                }
            }
            else if (op == 3 && !linked)
            {
                history.Add("link");
                await LinkSteamAsync(owner);
                linked = true;
            }
            else if (op == 4 && linked)
            {
                history.Add("unlink");
                Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);
                (linked, inAccount) = (false, null);
                numbered &= proof;
                foreach (var name in earned.Where(item => item.Value == "steam").Select(item => item.Key).ToList())
                {
                    earned.Remove(name);
                }
            }
            else if (op >= 5 && linked)
            {
                var kind = random.Next(4);
                string[] given = kind == 0 ? [.. All.Where(_ => random.Next(3) == 0)] : [];
                history.Add($"sync {new[] { "owned", "not-owned", "empty", "private" }[kind]} [{string.Join(',', given)}]");
                Steam.Games = kind switch { 0 => [(App, Title, 5)], 1 => [(App + 5, "Another", 5)], 2 => [], _ => null };
                Steam.Unlocked[(SteamId, App)] = given.ToDictionary(name => name, _ => Unlocked);
                var synced = await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");
                if (synced.IsSuccessStatusCode)
                {
                    using var scope = Services.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadUserAsync(owner.Id, Token);
                }
                else
                {
                    Assert.Equal(3, kind);
                }

                if (kind == 0)
                {
                    (numbered, inAccount) = (true, true);
                    foreach (var name in given)
                    {
                        earned[name] = "steam";
                    }
                }
                else if (kind == 1 && numbered)
                {
                    inAccount = false;
                }
            }
            else
            {
                continue;
            }

            var whole = numbered && (proof || (inAccount != false && linked) || earned.ContainsValue("steam"));
            var shown = whole ? All.Length : earned.Count;
            var outside = proof && shown > 0 && !earned.ContainsValue("steam") && (inAccount == false || !linked);
            var context = $"seed {seed}: {string.Join(" > ", history)}";
            var list = await ListAsync(owner, game);
            var items = list.GetProperty("items").EnumerateArray().Where(item => item.GetProperty("metric").GetString() == "steam").ToList();
            var card = (await GameAsync(owner, game)).GetProperty("progress");
            var recent = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/achievements/recent"))).GetArrayLength();
            var expected = $"{context} | shown {shown} earned {string.Join(',', earned.OrderBy(item => item.Key).Select(item => item.Value))} outside {outside} card {earned.Count}/{hours + shown} xp {earned.Count * 50} recent {earned.Count}";
            var obtained = $"{context} | shown {items.Count} earned {string.Join(',', items.Where(item => item.GetProperty("state").GetString() == "done").Select(item => item.GetProperty("source").GetString()).OrderBy(source => source).ToList().Count > 0 ? Sources(items, earned) : [])} outside {list.GetProperty("isOutsideSteamAccount").GetBoolean()} card {card.GetProperty("completed").GetInt32()}/{card.GetProperty("total").GetInt32()} xp {await XpAsync(owner) - await GeneralXpAsync(owner)} recent {recent}";
            Assert.Equal(expected, obtained);
            foreach (var item in items.Where(item => item.GetProperty("state").GetString() != "done"))
            {
                Assert.DoesNotContain("secret", item.GetRawText());
            }
        }
    }

    // The sources of the done items, in the order of the names of the model.
    private static IEnumerable<string> Sources(List<JsonElement> items, Dictionary<string, string> earned)
    {
        var done = items.Where(item => item.GetProperty("state").GetString() == "done")
            .ToDictionary(
                item => item.GetProperty("steam").GetProperty("name").GetProperty("en").GetString()!.Split(' ')[0],
                item => item.GetProperty("source").GetString()!);
        return done.OrderBy(item => item.Key).Select(item => item.Value);
    }

    [Fact]
    public async Task Names_count_only_when_exact_and_a_blank_one_is_ignored_and_not_the_whole_request()
    {
        var (owner, game, key) = await ArrangeAsync();

        var upper = await ReadAsync(await PutAsync(key, game, Record("A", "a ", "missing", "bad\0name")));
        Assert.Equal((0, 4), (upper.GetProperty("earned").GetArrayLength(), upper.GetProperty("ignored").GetInt32()));
        Assert.Equal(0, await XpAsync(owner));

        // An INI section or a JSON key of only spaces is a name that is in no list.
        var blank = await PutAsync(key, game, Record("a", " "));
        Assert.Equal(HttpStatusCode.OK, blank.StatusCode);
    }

    [Fact]
    public async Task The_limits_themselves_are_accepted()
    {
        var (_, game, key) = await ArrangeAsync();
        var names = Enumerable.Range(0, 500).Select(number => $"{number}".PadLeft(128, 'x')).ToArray();
        var body = new { steamAppId = App, achievements = names.Select(name => new { name, unlockedAt = "2020-01-01T00:00:00+00:00" }) };

        var answer = await ReadAsync(await PutAsync(key, game, body));

        Assert.Equal(500, answer.GetProperty("ignored").GetInt32());
        foreach (var over in new[] { names.Append("one-more").ToArray(), [new string('x', 129)] })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(key, game, Record(over))).StatusCode);
        }
    }

    [Fact]
    public async Task A_removed_game_and_a_device_of_another_person_get_404()
    {
        var (owner, game, key) = await ArrangeAsync();
        var (other, _) = await SeedUsersAsync();
        var theirs = await PairAsync(other);
        await AssertProblemAsync(await PutAsync(theirs, game, Record("a")), HttpStatusCode.NotFound, "game_not_found");
        Assert.True((await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}")).IsSuccessStatusCode);

        await AssertProblemAsync(await PutAsync(key, game, Record("a")), HttpStatusCode.NotFound, "game_not_found");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Steam_and_the_app_in_either_order_count_once_with_the_date_of_steam(bool isAppFirst)
    {
        var (owner, game, key) = await ArrangeAsync();
        await LinkSteamAsync(owner);
        Steam.Games = [(App, Title, 5)];
        Steam.Unlocked[(SteamId, App)] = new() { ["a"] = Unlocked };
        var record = new { steamAppId = App, achievements = new[] { new { name = "a", unlockedAt = "2021-05-05T00:00:00Z" } } };
        if (isAppFirst)
        {
            await ReadAsync(await PutAsync(key, game, record));
        }

        await SyncAndReadAsync(owner);
        var again = await ReadAsync(await PutAsync(key, game, record));

        Assert.Equal(0, again.GetProperty("earned").GetArrayLength());
        var done = Assert.Single((await ListAsync(owner, game)).GetProperty("items").EnumerateArray(),
            item => item.GetProperty("metric").GetString() == "steam" && item.GetProperty("state").GetString() == "done");
        Assert.Equal("steam", done.GetProperty("source").GetString());
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(Unlocked), done.GetProperty("earnedAt").GetDateTime().ToUniversalTime());
        Assert.Equal(50, await XpAsync(owner));
    }

    [Fact]
    public async Task Changing_the_steam_game_of_the_entry_takes_what_both_origins_gave()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReadAsync(await PutAsync(key, game, Record("b")));
        await LinkSteamAsync(owner);
        Steam.Games = [(App, Title, 5), (App + 5, "Another", 5)];
        Steam.Unlocked[(SteamId, App)] = new() { ["a"] = Unlocked };
        await SyncAndReadAsync(owner);
        Assert.Equal(100, await XpAsync(owner) - await GeneralXpAsync(owner));

        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/steam/games/{App + 5}/library/{game}"));

        Assert.Equal(0, await XpAsync(owner) - await GeneralXpAsync(owner));
        Assert.False((await ListAsync(owner, game)).GetProperty("isOutsideSteamAccount").GetBoolean());
        // The number that is there now is not changed by the app.
        await AssertProblemAsync(await PutAsync(key, game, Record("a")), HttpStatusCode.BadRequest, "steam_app_mismatch");
    }

    [Fact]
    public async Task The_same_game_twice_pays_xp_once_and_the_level_follows_the_xp()
    {
        var (owner, game, key) = await ArrangeAsync();
        var second = (await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = "Invented Quest II", catalogId = _catalogId })))
            ;
        Assert.True(second.TryGetProperty("id", out var id));

        await ReadAsync(await PutAsync(key, game, Record("a", "b", "secret")));
        var once = await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress"));
        await ReadAsync(await PutAsync(key, id.GetInt32(), Record("a", "b", "secret")));
        var twice = await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress"));

        var general = await GeneralXpAsync(owner);
        Assert.Equal(150, await XpAsync(owner) - general);
        Assert.Equal((once.GetProperty("xp").GetInt64(), once.GetProperty("level").GetInt32()), (twice.GetProperty("xp").GetInt64(), twice.GetProperty("level").GetInt32()));
    }

    [Fact]
    public async Task Sending_while_steam_is_read_counts_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        await LinkSteamAsync(owner);
        Steam.Games = [(App, Title, 5)];
        Steam.Unlocked[(SteamId, App)] = new() { ["a"] = Unlocked };
        await ReadAsync(await PutAsync(key, game, Record()));
        Clock.Advance(TimeSpan.FromHours(1));
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        using var scope = Services.CreateScope();

        await Task.WhenAll(
            scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadUserAsync(owner.Id, Token),
            PutAsync(key, game, Record("a")), PutAsync(key, game, Record("a")));

        Assert.Equal(50, await XpAsync(owner));
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $$$"""[{"id":{{{_catalogId}}},"name":"{{{Title}}}"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = Title, catalogId = _catalogId }));
        Igdb.ExternalGames = $$$"""[{"uid":"{{{App}}}","game":{"id":{{{_catalogId}}},"name":"{{{Title}}}"}}]""";
        Steam.Achievements[App] = [new("a", 60), new("b", 60), new("secret", 60, IsHidden: true)];
        return (owner, created.GetProperty("id").GetInt32(), await PairAsync(owner));
    }

    private object Record(params string[] names) => new { steamAppId = App, achievements = names.Select(name => new { name }).ToArray() };

    private Task<HttpResponseMessage> PutAsync(string key, int game, object body) =>
        AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/steam-record", body);

    private async Task<JsonElement> ListAsync(User user, int game) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"));

    private async Task<long> XpAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/progress"))).GetProperty("xp").GetInt64();

    private async Task<long> GeneralXpAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/achievements/general")))
            .EnumerateArray().Sum(item => item.GetProperty("earnedXp").GetInt64());

    private async Task<string> MedalsAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/medals"))).GetRawText();

    private async Task SyncAndReadAsync(User user)
    {
        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadUserAsync(user.Id, Token);
    }
}
