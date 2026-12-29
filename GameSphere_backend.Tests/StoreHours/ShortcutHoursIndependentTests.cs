#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.StoreHours;

/// <summary>The Steam totals of a program added from outside: a random model, and changes during the check.</summary>
public sealed class ShortcutHoursIndependentTests(PostgreSqlFixture database)
    : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int AppId = 620;
    private const int CatalogId = 810_000;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Sessions_and_totals_in_any_order_follow_the_model(int seed)
    {
        var (game, keys) = await ArrangeAsync(CatalogId + seed * 10);
        var random = new Random(seed);
        var expected = 0;
        var sent = new List<(Guid Id, DateTime Start, int Minutes)>();
        for (var step = 0; step < 40; step++)
        {
            var key = keys[random.Next(2)];
            var choice = random.Next(5);
            HttpResponseMessage response;
            if (choice == 0)
            {
                var minutes = random.Next(1, 60);
                Clock.Advance(TimeSpan.FromMinutes(minutes + 1));
                var session = (Guid.NewGuid(), Clock.GetUtcNow().UtcDateTime.AddMinutes(-minutes), minutes);
                sent.Add(session);
                expected += minutes;
                response = await SessionAsync(key, game, session);
            }
            else if (choice == 1 && sent.Count > 0)
            {
                // Sent again, which the hours already have.
                response = await SessionAsync(key, game, sent[random.Next(sent.Count)]);
            }
            else
            {
                var minutes = random.Next(0, 1500);
                var store = new[] { "steam-shortcut", "steam-official", "heroic" }[random.Next(3)];
                expected = Math.Max(expected, minutes);
                response = await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/store-hours",
                    store == "steam-official" ? new { store, steamAppId = AppId, minutes } : new { store, minutes });
            }

            await ReadAsync(response);
            Assert.Equal((step, expected), (step, await MinutesAsync(game)));
        }
    }

    [Theory]
    [InlineData("another")]
    [InlineData("none")]
    [InlineData("deleted")]
    public async Task A_change_of_the_entry_while_the_catalogue_is_asked_changes_nothing(string change)
    {
        var catalogId = CatalogId + 100 + change.Length * 10;
        var (game, keys) = await ArrangeAsync(catalogId);
        var other = await ArrangeAsync(catalogId + 1);
        var isChanged = false;
        Igdb.NextGamesResponse = () =>
        {
            using var context = CreateContext();
            var entries = context.LibraryEntries.Where(entry => entry.Id == game);
            if (change == "deleted")
            {
                entries.ExecuteDelete();
            }
            else
            {
                // The other entry is of another person, so the same catalogue number is free for this one.
                int? next = change == "another" ? catalogId + 1 : null;
                entries.ExecuteUpdate(set => set.SetProperty(entry => entry.CatalogGameId, next));
            }

            isChanged = true;
            return StubIgdbHandler.Json(Links(catalogId));
        };

        var response = await AsDeviceAsync(
            keys[0], HttpMethod.Put, $"/api/library/{game}/store-hours", new { store = "steam-official", steamAppId = AppId, minutes = 100 });

        Assert.True(isChanged, "The catalogue was not asked.");
        Assert.NotEqual(other.Game, game);
        await AssertProblemAsync(
            response,
            change == "deleted" ? HttpStatusCode.NotFound : HttpStatusCode.BadRequest,
            change == "deleted" ? "game_not_found" : "steam_app_mismatch");
        await using var after = CreateContext();
        Assert.False(await after.LibraryEntries.Where(entry => entry.Id == game).AnyAsync(entry => entry.PlayTimes.Any(), Token));
    }

    private static string Links(int catalogId) =>
        $$$"""[{"uid":"{{{AppId}}}","game":{"id":{{{catalogId}}},"name":"Made up"}}]""";

    private async Task<(int Game, string[] Keys)> ArrangeAsync(int catalogId)
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $$$"""[{"id":{{{catalogId}}},"name":"Made up {{{catalogId}}}"}]""";
        var created = await ReadAsync(
            await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = $"Made up {catalogId}", catalogId }));
        Igdb.ExternalGames = Links(catalogId);
        return (created.GetProperty("id").GetInt32(), [await PairAsync(owner), await PairAsync(owner, "Second")]);
    }

    private Task<HttpResponseMessage> SessionAsync(string key, int game, (Guid Id, DateTime Start, int Minutes) session) =>
        AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/sessions/{session.Id}",
            new { startedAt = session.Start, minutes = session.Minutes });

    private async Task<int> MinutesAsync(int game)
    {
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.AsNoTracking().Include(found => found.PlayTimes).SingleAsync(found => found.Id == game, Token);
        return entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Select(record => record.Minutes).SingleOrDefault();
    }
}
