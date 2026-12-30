#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

public sealed partial class SteamTests
{
    [Fact]
    public async Task The_rarest_achievements_are_epic_legendary_and_unique()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 5), new("b", 4.9), new("c", 2), new("d", 1.9), new("e", 0.5), new("f", 0.4), new("g", 0)];
        var game = await LinkedGameAsync(owner, app);

        await ReadAchievementsAsync(owner);

        Assert.Equal(
            ["hard", "epic", "epic", "legendary", "legendary", "unique", "unique"],
            (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("difficulty").GetString()));
    }

    [Fact]
    public async Task Exact_percentage_limits_are_kept_after_a_later_reading_with_other_percentages()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 5), new("b", 4.99), new("c", 2), new("d", 1.99), new("e", 0.5), new("f", 0.49)];
        var game = await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        string[] expected = ["hard", "epic", "epic", "legendary", "legendary", "unique"];
        async Task<string?[]> DifficultiesAsync() => (await SteamItemsAsync(owner, game))
            .OrderBy(item => item.GetProperty("tier").GetInt32()).Select(item => item.GetProperty("difficulty").GetString()).ToArray();
        Assert.Equal(expected, await DifficultiesAsync());

        _steam.Achievements[app] = [new("a", 0.1), new("b", 0.1), new("c", 90), new("d", 90), new("e", 90), new("f", 90)];
        _clock.Offset += TimeSpan.FromDays(8);
        await ReadAchievementsAsync(owner);

        // The percentage was read again, and the difficulty did not move.
        Assert.Contains(await SteamItemsAsync(owner, game), item => item.GetProperty("steam").GetProperty("percent").GetDouble() == 90);
        Assert.Equal(expected, await DifficultiesAsync());
    }

    [Fact]
    public async Task The_same_steam_game_under_two_titles_is_one_complete_game()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        await LinkedGameAsync(owner, app);
        var other = await CreateGameAsync(owner, $"Another edition {app}");
        Assert.True((await SendAsync(owner, HttpMethod.Put, $"/api/steam/games/{app}/library/{other}")).IsSuccessStatusCode);
        await ReadAchievementsAsync(owner);
        Assert.Single(await SteamItemsAsync(owner, other), item => item.GetProperty("state").GetString() == "done");

        Assert.Equal(1, await CompleteGamesAsync(owner));
    }

    [Fact]
    public async Task Unlinking_steam_takes_the_complete_games_away()
    {
        var (owner, _) = await SeedUsersAsync();
        var app = NewApp();
        _steam.Achievements[app] = [new("a", 60)];
        Unlock(app, ("a", Unlocked));
        await LinkedGameAsync(owner, app);
        await ReadAchievementsAsync(owner);
        Assert.Equal(1, await CompleteGamesAsync(owner));
        var before = await XpAsync(owner);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);

        Assert.Equal(0, await CompleteGamesAsync(owner));
        // The easy achievement of Steam and the medium goal of one complete game.
        Assert.Equal(before - 150, await XpAsync(owner));
    }

    private async Task<long> CompleteGamesAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/achievements/general"))).EnumerateArray()
            .Single(group => group.GetProperty("id").GetString() == "completeGames").GetProperty("value").GetInt64();

    [Fact]
    public async Task Migration_raises_the_stored_difficulties_and_goes_back()
    {
        await using var shared = CreateContext();
        var address = new NpgsqlConnectionStringBuilder(shared.Database.GetConnectionString()) { Database = "difficulty_migration" };
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(address.ConnectionString).Options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261222100748_AddSteamAchievements", Token);
        var tier = 0;
        GameAchievement Goal(string metric, long target, AchievementDifficulty difficulty) =>
            new() { GameKey = "game", Metric = metric, Tier = ++tier, Target = target, Difficulty = difficulty };
        void Steam(double percent, AchievementDifficulty difficulty) => context.Add(new SteamAchievement
        {
            AppId = 1, ApiName = $"{percent}", NamePt = "a", NameEn = "a", Percent = percent, GameAchievement = Goal("steam", 1, difficulty),
        });
        Steam(4.9, AchievementDifficulty.Epic);
        Steam(2, AchievementDifficulty.Epic);
        Steam(1.9, AchievementDifficulty.Epic);
        Steam(0.5, AchievementDifficulty.Epic);
        Steam(0.4, AchievementDifficulty.Epic);
        // Fixed when it was first read, so it does not move even if it is rare now.
        Steam(0.1, AchievementDifficulty.Hard);
        context.AddRange(
            Goal("hours", 1000, AchievementDifficulty.Epic), Goal("hours", 2000, AchievementDifficulty.Epic),
            Goal("hours", 5000, AchievementDifficulty.Epic), Goal("mined", 5000, AchievementDifficulty.Epic));
        // A goal that only the new version has, earned from a stored save.
        var user = CreateUser("difficulty@example.com", "Difficulty");
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);
        // Written by hand, because the entity of today has columns that this old schema does not have.
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "LibraryEntries" ("UserId", "Title", "Description", "Genres", "CardColor", "Status", "GameKey", "LastSaveVersion", "CreatedAt", "UpdatedAt") VALUES ({user.Id}, 'Minecraft', '', ARRAY[]::text[], 'Sea', 'Playing', 'minecraft', 0, now(), now())""", Token);
        var entryId = await context.LibraryEntries.Select(candidate => candidate.Id).SingleAsync(Token);
        GameAchievement Jumps(int step, long target, AchievementDifficulty difficulty) =>
            new() { GameKey = "minecraft", Metric = "jumps", Tier = step, Target = target, Difficulty = difficulty };
        var legendary = Jumps(9, 600_000, AchievementDifficulty.Legendary);
        context.AddRange(
            Jumps(8, 250_000, AchievementDifficulty.Epic),
            legendary);
        await context.SaveChangesAsync(Token);
        // By hand too: the old schema does not have the date of the file or why a save was not read.
        var storageKey = Guid.NewGuid();
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "SaveFiles" ("LibraryEntryId", "Version", "FileName", "StorageKey", "SizeBytes", "UploadedAt", "ReaderId", "ReadRevision") VALUES ({entryId}, 1, 'stats.json', {storageKey}, 1, now(), 'minecraft', 0)""", Token);
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "SaveMetrics" ("SaveFileId", "Key", "Value") SELECT "Id", 'jumps', 10000000 FROM "SaveFiles" WHERE "StorageKey" = {storageKey}""", Token);
        // By hand too: the old schema does not say where an achievement came from.
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "EarnedAchievements" ("LibraryEntryId", "GameAchievementId", "EarnedAt") VALUES ({entryId}, {legendary.Id}, now())""", Token);
        context.ChangeTracker.Clear();
        Task<List<string>> JumpsAsync() => context.GameAchievements.AsNoTracking().Where(goal => goal.Metric == "jumps")
            .OrderBy(goal => goal.Tier).Select(goal => goal.Difficulty.ToString()).ToListAsync(Token);

        async Task<string> DifficultiesAsync() => string.Join(' ',
            (await context.GameAchievements.AsNoTracking().Where(goal => goal.GameKey == "game").OrderBy(goal => goal.Tier).ToListAsync(Token)).Select(goal => goal.Difficulty));

        await migrator.MigrateAsync(cancellationToken: Token);
        Assert.Equal("Epic Epic Legendary Legendary Unique Hard Epic Legendary Unique Epic", await DifficultiesAsync());
        await migrator.MigrateAsync("20261222100748_AddSteamAchievements", Token);
        Assert.Equal("Epic Epic Epic Epic Epic Hard Epic Epic Epic Epic", await DifficultiesAsync());
        // The goals of a save that only the new version knows are removed, with who earned them.
        Assert.Equal(["Epic"], await JumpsAsync());
        Assert.Equal(0, await context.EarnedAchievements.CountAsync(Token));

        await migrator.MigrateAsync(cancellationToken: Token);
        using (var scope = Services.CreateScope())
        {
            await ActivatorUtilities.CreateInstance<AchievementService>(scope.ServiceProvider, context).CompleteStoredSetsAsync(Token);
        }

        Assert.Equal(["Epic", "Legendary", "Unique"], await JumpsAsync());
        Assert.Equal(2, await context.EarnedAchievements.CountAsync(Token));
        await context.Database.EnsureDeletedAsync(Token);
    }
}
