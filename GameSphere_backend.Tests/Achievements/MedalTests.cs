#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Medals;
using GameSphere_backend.Features.Saves;
using Microsoft.EntityFrameworkCore;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class MedalTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public MedalTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_games_every_medal_is_still_to_earn()
    {
        var (user, _) = await SeedUsersAsync();

        var medals = await MedalsAsync(user);

        Assert.Equal(75, medals.Count);
        Assert.All(medals.Values, medal =>
        {
            // Every account starts at level 1.
            Assert.Equal((medal.GetProperty("id").GetString() == "level" ? 1L : 0L, 0), State(medal));
            Assert.Equal(8, medal.GetProperty("goals").GetArrayLength());
        });
    }

    [Fact]
    public async Task Games_genres_and_hours_count_only_for_their_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var games = new List<int>();
        for (var number = 1; number <= 5; number++)
        {
            games.Add(await CreateGameAsync(owner, $"Game {number}", number <= 3 ? ["action", "rpg"] : ["rpg"]));
        }

        // 49 h 59 min is not 50 hours yet.
        await SetMinutesAsync(owner, games[0], 40 * 60);
        await SetMinutesAsync(owner, games[1], 9 * 60 + 59);
        var before = await MedalsAsync(owner);
        await SetMinutesAsync(owner, games[1], 10 * 60);
        var after = await MedalsAsync(owner);

        Assert.Equal((5L, 1), State(before["games"]));
        Assert.Equal((3L, 1), State(before["action"]));
        Assert.Equal((5L, 1), State(before["rpg"]));
        Assert.Equal((0L, 0), State(before["puzzle"]));
        Assert.Equal((49L, 0), State(before["hours"]));
        Assert.Equal((50L, 1), State(after["hours"]));
        Assert.All((await MedalsAsync(other)).Where(medal => medal.Key != "level"), medal => Assert.Equal((0L, 0), State(medal.Value)));
    }

    [Fact]
    public async Task Achievements_count_once_and_give_no_extra_xp()
    {
        var (user, _) = await SeedUsersAsync();
        await UploadAsync(user, await CreateGameAsync(user, "Minecraft"));
        var progress = await ReadAsync(user, "/api/library/progress");
        var once = await MedalsAsync(user);

        await UploadAsync(user, await CreateGameAsync(user, "My other world"));
        var twice = await MedalsAsync(user);

        Assert.Equal(progress.GetProperty("completed").GetInt64(), State(once["achievements"]).Value);
        Assert.InRange(State(once["hard"]).Value, 1, State(once["achievements"]).Value - 1);
        Assert.Equal(State(once["achievements"]), State(twice["achievements"]));
        Assert.Equal(State(once["hard"]), State(twice["hard"]));
        Assert.Equal(progress.GetRawText(), (await ReadAsync(user, "/api/library/progress")).GetRawText());
    }

    [Fact]
    public async Task Medals_alone_give_no_xp()
    {
        var (user, _) = await SeedUsersAsync();
        for (var number = 1; number <= 5; number++)
        {
            // Never played, so there is no achievement of hours or of games, only the medal.
            await CreateGameAsync(user, $"Game {number}");
        }

        Assert.Equal((5L, 1), State((await MedalsAsync(user))["games"]));
        Assert.Equal(0, (await ReadAsync(user, "/api/library/progress")).GetProperty("xp").GetInt64());
    }

    [Fact]
    public async Task The_medals_come_grouped_in_the_order_of_the_page()
    {
        var (user, _) = await SeedUsersAsync();

        var groups = (await ReadAsync(user, "/api/library/medals")).EnumerateArray()
            .Select(medal => medal.GetProperty("group").GetString()).ToList();

        Assert.Equal(
            ["library", "hours", "dedication", "eras", "achievements", "saves", "genres",
                "styles", "settings", "modes", "perspectives", "series", "studios", "acclaimed"],
            groups.Distinct());
        Assert.Equal([3, 6, 2, 4, 5, 1, 14, 10, 12, 6, 5, 2, 3, 2], groups.GroupBy(group => group).Select(group => group.Count()));
    }

    [Fact]
    public async Task A_repeated_game_counts_once_with_its_highest_hours()
    {
        var (user, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(user, "Same game", "action");
        var second = await CreateGameAsync(user, "Another name", "rpg");
        var catalog = await AddCatalogGameAsync(story: 600, complete: 3000);
        await LinkAsync(first, catalog, new DateOnly(1999, 5, 1), GameStatus.Finished);
        await LinkAsync(second, catalog, new DateOnly(1999, 5, 1), GameStatus.Playing);
        await SetMinutesAsync(user, first, 120);
        await SetMinutesAsync(user, second, 100 * 60);

        var medals = await MedalsAsync(user);

        Assert.All(
            ["games", "finished", "years", "games10h", "games50h", "games100h", "story", "complete", "before2000", "action", "rpg"],
            id => Assert.Equal(1L, State(medals[id]).Value));
        Assert.All(["hours", "singleGame", "actionHours", "rpgHours"], id => Assert.Equal(100L, State(medals[id]).Value));
        Assert.Equal(0L, State(medals["endlessHours"]).Value);
    }

    [Fact]
    public async Task Endless_games_and_games_without_length_or_date_have_their_limits()
    {
        var (user, _) = await SeedUsersAsync();
        var endless = await CreateGameAsync(user, "Endless");
        var unknown = await CreateGameAsync(user, "Unknown");
        await LinkAsync(endless, await AddCatalogGameAsync(story: 60, complete: 60, isEndless: true), new DateOnly(2020, 1, 1), GameStatus.Playing);
        await SetMinutesAsync(user, endless, 90);
        await SetMinutesAsync(user, unknown, 90);

        var medals = await MedalsAsync(user);

        Assert.Equal(1L, State(medals["endlessHours"]).Value);
        Assert.Equal(3L, State(medals["hours"]).Value);
        Assert.Equal(0L, State(medals["story"]).Value);
        Assert.Equal(0L, State(medals["complete"]).Value);
        Assert.Equal(1L, State(medals["years2020"]).Value);
        Assert.Equal(1L, State(medals["years"]).Value);
        Assert.Equal(0L, State(medals["years2010"]).Value);
    }

    [Fact]
    public async Task Full_cards_saves_epics_and_level_agree_with_the_rest_of_the_site()
    {
        var (user, _) = await SeedUsersAsync();
        var full = await CreateGameAsync(user, "Short game");
        await LinkAsync(full, await AddCatalogGameAsync(story: 100, complete: 300), null, GameStatus.Playing);
        await SetMinutesAsync(user, full, 600);
        var minecraft = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, minecraft, EverythingDone());
        var unread = await CreateGameAsync(user, "Unread");
        await using (var context = CreateContext())
        {
            context.SaveFiles.Add(new SaveFile { LibraryEntryId = unread, Version = 1, FileName = "a.sav", StorageKey = Guid.NewGuid(), SizeBytes = 1, UploadedAt = DateTime.UtcNow });
            await context.SaveChangesAsync(Token);
        }

        var medals = await MedalsAsync(user);
        var card = (await ReadAsync(user, $"/api/library/{full}")).GetProperty("progress");

        Assert.Equal(card.GetProperty("total").GetInt32(), card.GetProperty("completed").GetInt32());
        Assert.Equal(1L, State(medals["fullCard"]).Value);
        Assert.Equal(1L, State(medals["saves"]).Value);
        Assert.Equal((await ReadAsync(user, "/api/library/progress")).GetProperty("level").GetInt64(), State(medals["level"]).Value);
        await using var earned = CreateContext();
        var epics = await earned.EarnedAchievements.CountAsync(item => item.LibraryEntry!.UserId == user.Id && (item.GameAchievement!.Difficulty == AchievementDifficulty.Epic
            || item.GameAchievement.Difficulty == AchievementDifficulty.Legendary || item.GameAchievement.Difficulty == AchievementDifficulty.Unique), Token);
        Assert.True(epics > 0);
        Assert.Equal(epics, State(medals["epic"]).Value);
    }

    [Fact]
    public void The_75_medals_have_the_groups_and_goals_of_the_plan()
    {
        string[] expected =
        [
            "games library 5,15,40,100,250,500,1000,2000", "finished library 1,5,15,40,100,250,500,1000", "years library 3,8,15,25,35,40,45,50",
            "hours hours 50,200,1000,2500,10000,20000,50000,100000", "singleGame hours 25,100,250,1000,5000,7500,10000,20000", "games10h hours 3,10,25,75,200,400,750,1500",
            "games50h hours 1,5,15,40,100,200,400,750", "games100h hours 1,3,10,25,75,150,300,500", "endlessHours hours 50,200,500,2000,5000,10000,20000,50000",
            "story dedication 1,5,15,40,100,250,500,1000", "complete dedication 1,3,10,25,75,150,300,500",
            "before2000 eras 1,3,8,20,50,100,200,400", "years2000 eras 1,5,10,25,60,120,250,500", "years2010 eras 3,8,20,50,120,250,500,1000", "years2020 eras 3,10,25,60,150,300,600,1000",
            "achievements achievements 10,50,150,500,2000,5000,10000,25000", "hard achievements 3,15,50,150,500,1500,5000,10000", "epic achievements 1,5,15,50,150,400,1000,2500",
            "fullCard achievements 1,3,10,25,75,150,300,500", "level achievements 5,10,25,50,100,150,200,300",
            "saves saves 1,3,10,25,60,120,250,500",
            .. new[] { "action", "adventure", "platformer", "puzzle", "rpg", "simulation", "survival" }.SelectMany(genre => new[]
            {
                $"{genre} genres 3,8,20,50,120,250,500,1000", $"{genre}Hours genres 25,100,300,1000,3000,7500,15000,30000",
            }),
            .. Common("styles", "shooter", "strategy", "indie"),
            .. Rare("styles", "racing", "sport", "fighting", "hackAndSlash", "cards", "narrative", "arcade"),
            .. Common("settings", "openWorld", "fantasy", "scienceFiction", "horror", "sandbox"),
            .. Rare("settings", "historical", "stealth", "warfare", "drama", "comedy", "mystery", "business"),
            "solo modes 5,15,40,100,250,500,1000,2000", .. Common("modes", "multiplayer", "coop"), .. Rare("modes", "splitScreen", "mmo", "battleRoyale"),
            .. Common("perspectives", "firstPerson", "thirdPerson", "topDown"), .. Rare("perspectives", "sideView", "virtualReality"),
            "seriesFan series 2,3,5,8,12,16,20,25", "seriesCollector series 1,3,8,15,30,50,80,120",
            "studios studios 5,15,40,80,150,300,500,800", "favouriteStudio studios 2,4,7,12,20,30,40,50", "countries studios 3,7,12,18,25,30,35,40",
            "rated80 acclaimed 3,10,25,60,150,300,500,800", "rated90 acclaimed 1,3,10,25,50,75,100,150",
        ];

        Assert.Equal(expected, Medal.All.Select(medal => $"{medal.Id} {medal.Group} {string.Join(',', medal.Goals)}"));
    }

    [Fact]
    public void Each_tier_is_reached_exactly_at_its_goal_and_the_top_one_stays()
    {
        Assert.All(Medal.All, medal =>
        {
            for (var index = 0; index < 8; index++)
            {
                Assert.Equal(index, MedalDto.From(medal, medal.Goals[index] - 1).Tier);
                Assert.Equal(index + 1, MedalDto.From(medal, medal.Goals[index]).Tier);
            }

            Assert.Equal(8, MedalDto.From(medal, medal.Goals[7] * 10L).Tier);
        });
    }

    [Theory]
    [InlineData("games10h", 599, 0)]
    [InlineData("games10h", 600, 1)]
    [InlineData("games50h", 2999, 0)]
    [InlineData("games50h", 3000, 1)]
    [InlineData("games100h", 5999, 0)]
    [InlineData("games100h", 6000, 1)]
    [InlineData("singleGame", 1499, 24)]
    [InlineData("singleGame", 1500, 25)]
    public void Hours_of_one_game_do_not_round_up(string id, int minutes, long value) =>
        Assert.Equal(value, ValueOf(id, Game(minutes)));

    [Fact]
    public void Parts_of_an_hour_of_several_games_add_up()
    {
        Assert.Equal(1, ValueOf("hours", Game(30), Game(30)));
        Assert.Equal(49, ValueOf("hours", Game(49 * 60 + 30), Game(29)));
        Assert.Equal(50, ValueOf("hours", Game(49 * 60 + 30), Game(30)));
        Assert.Equal(49, ValueOf("singleGame", Game(49 * 60 + 30), Game(30)));
    }

    [Theory]
    [InlineData(1999, "before2000")]
    [InlineData(2000, "years2000")]
    [InlineData(2009, "years2000")]
    [InlineData(2010, "years2010")]
    [InlineData(2019, "years2010")]
    [InlineData(2020, "years2020")]
    [InlineData(null, null)]
    public void A_release_date_belongs_to_one_era(int? year, string? era)
    {
        var game = Game(released: year is { } known ? new DateOnly(known, known % 10 == 9 ? 12 : 1, known % 10 == 9 ? 31 : 1) : null);

        Assert.All(["before2000", "years2000", "years2010", "years2020"], id => Assert.Equal(id == era ? 1 : 0, ValueOf(id, game)));
    }

    [Fact]
    public void Release_years_count_once_each()
    {
        Assert.Equal(2, ValueOf("years",
            Game(released: new DateOnly(2000, 1, 1)), Game(released: new DateOnly(2000, 12, 31)),
            Game(released: new DateOnly(2001, 1, 1)), Game()));
    }

    [Theory]
    [InlineData(299, 300, 900, false, 0, 0)]
    [InlineData(300, 300, 900, false, 1, 0)]
    [InlineData(899, 300, 900, false, 1, 0)]
    [InlineData(900, 300, 900, false, 1, 1)]
    [InlineData(9000, null, null, false, 0, 0)]
    [InlineData(9000, 0, 0, false, 0, 0)]
    [InlineData(9000, null, 900, false, 0, 1)]
    [InlineData(9000, 300, 900, true, 0, 0)]
    public void Dedication_needs_a_known_time_and_a_game_with_an_end(int minutes, int? story, int? complete, bool endless, int stories, int completes)
    {
        var game = Game(minutes) with { StoryMinutes = story, CompleteMinutes = complete, IsEndless = endless };

        Assert.Equal((stories, completes), (ValueOf("story", game), ValueOf("complete", game)));
    }

    [Fact]
    public async Task Titles_written_by_hand_that_name_the_same_game_count_once()
    {
        var (user, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(user, "Hades", "action");
        var second = await CreateGameAsync(user, "HADES!", "action");
        await LinkAsync(second, null, new DateOnly(2020, 9, 17), GameStatus.Finished);
        await SetMinutesAsync(user, first, 11 * 60);
        await SetMinutesAsync(user, second, 10 * 60);

        var medals = await MedalsAsync(user);

        Assert.All(["games", "finished", "years", "games10h", "years2020", "action"], id => Assert.Equal((id, 1L), (id, State(medals[id]).Value)));
        Assert.All(["hours", "singleGame", "actionHours"], id => Assert.Equal((id, 11L), (id, State(medals[id]).Value)));
    }

    [Fact]
    public async Task A_title_written_by_hand_joins_the_catalogue_game_with_that_title()
    {
        var (user, _) = await SeedUsersAsync();
        var linked = await CreateGameAsync(user, "Hades", "action");
        var byHand = await CreateGameAsync(user, "HADES!", "rpg");
        await LinkAsync(linked, await AddCatalogGameAsync(story: 600, complete: 3000), null, GameStatus.Playing);
        await SetMinutesAsync(user, linked, 2 * 60);
        await SetMinutesAsync(user, byHand, 11 * 60);

        var medals = await MedalsAsync(user);

        Assert.All(["games", "games10h", "story", "action", "rpg"], id => Assert.Equal((id, 1L), (id, State(medals[id]).Value)));
        Assert.All(["hours", "singleGame"], id => Assert.Equal((id, 11L), (id, State(medals[id]).Value)));
    }

    [Fact]
    public async Task A_title_shared_by_two_catalogue_games_is_not_joined()
    {
        var (user, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(user, "Doom");
        var second = await CreateGameAsync(user, "DOOM");
        await CreateGameAsync(user, "Doom!");
        await LinkAsync(first, await AddCatalogGameAsync(story: 600, complete: 3000), null, GameStatus.Playing);
        await LinkAsync(second, await AddCatalogGameAsync(story: 600, complete: 3000), null, GameStatus.Playing);

        Assert.Equal(3L, State((await MedalsAsync(user))["games"]).Value);
    }

    [Theory]
    [InlineData(0, 1L)]
    [InlineData(1, 0L)]
    public async Task A_release_date_after_today_is_unknown(int daysAhead, long counted)
    {
        var (user, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(user, "Soon");
        await LinkAsync(game, null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(daysAhead), GameStatus.Playing);

        var medals = await MedalsAsync(user);

        Assert.Equal((counted, counted), (State(medals["years"]).Value, State(medals["years2020"]).Value));
    }

    [Fact]
    public async Task A_full_card_needs_the_hour_and_the_save_achievements_of_the_card()
    {
        var (user, _) = await SeedUsersAsync();
        await CreateGameAsync(user, "No achievements");
        Assert.Equal(0L, State((await MedalsAsync(user))["fullCard"]).Value);
        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game, EverythingDone());

        async Task<bool> AgreesAsync()
        {
            var card = (await ReadAsync(user, $"/api/library/{game}")).GetProperty("progress");
            var full = card.GetProperty("total").GetInt32() > 0 && card.GetProperty("completed").GetInt32() == card.GetProperty("total").GetInt32();
            Assert.Equal(full ? 1L : 0L, State((await MedalsAsync(user))["fullCard"]).Value);
            return full;
        }

        await AgreesAsync();
        await SetMinutesAsync(user, game, 60);
        Assert.False(await AgreesAsync());
        await SetMinutesAsync(user, game, 500_000);
        Assert.True(await AgreesAsync());
    }

    [Fact]
    public async Task Only_games_with_a_read_save_count_and_each_one_once()
    {
        var (user, _) = await SeedUsersAsync();
        await UploadAsync(user, await CreateGameAsync(user, "Mystery"), "nothing a reader understands");
        Assert.Equal(0L, State((await MedalsAsync(user))["saves"]).Value);

        var game = await CreateGameAsync(user, "Minecraft");
        await UploadAsync(user, game);
        await UploadAsync(user, game);
        await UploadAsync(user, await CreateGameAsync(user, "MINECRAFT!"));

        Assert.Equal(1L, State((await MedalsAsync(user))["saves"]).Value);
    }

    [Fact]
    public async Task The_chosen_source_of_hours_is_the_one_that_counts()
    {
        var (user, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(user, "Hades");
        var import = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/hours/import", user);
        import.Content = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("game,hours\nHades,120")), "file", "hours.csv" } };
        await SendAsync(import, HttpStatusCode.OK);
        await SetMinutesAsync(user, game, 5 * 60);

        var manual = await MedalsAsync(user);
        var select = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours/source", user);
        select.Content = JsonContent.Create(new { source = "file" });
        await SendAsync(select, HttpStatusCode.OK);
        var file = await MedalsAsync(user);

        Assert.Equal((5L, 0L), (State(manual["hours"]).Value, State(manual["games100h"]).Value));
        Assert.Equal((120L, 1L), (State(file["hours"]).Value, State(file["games100h"]).Value));
    }

    [Fact]
    public async Task Removing_a_game_lowers_the_medals_and_each_person_sees_their_own()
    {
        var (owner, other) = await SeedUsersAsync();
        var games = new List<int>();
        for (var number = 1; number <= 5; number++)
        {
            games.Add(await CreateGameAsync(owner, $"Game {number}"));
        }

        await CreateGameAsync(other, "Theirs");
        Assert.Equal((5L, 1), State((await MedalsAsync(owner))["games"]));
        Assert.Equal((1L, 0), State((await MedalsAsync(other))["games"]));

        using (var request = CreateAuthorizedRequest(HttpMethod.Delete, $"/api/library/{games[0]}", owner))
        {
            using var response = await Client.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal((4L, 0), State((await MedalsAsync(owner))["games"]));
    }

    [Fact]
    public async Task The_medals_need_an_account()
    {
        using var response = await Client.GetAsync("/api/library/medals", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("shooter", "shooter")]
    [InlineData("strategy", "strategy real-time-strategy-rts turn-based-strategy-tbs 4x-explore-expand-exploit-and-exterminate")]
    [InlineData("indie", "indie")]
    [InlineData("racing", "racing")]
    [InlineData("sport", "sport")]
    [InlineData("fighting", "fighting")]
    [InlineData("hackAndSlash", "hack-and-slash-beat-em-up")]
    [InlineData("cards", "card-and-board-game")]
    [InlineData("narrative", "visual-novel point-and-click")]
    [InlineData("arcade", "arcade pinball")]
    [InlineData("openWorld", "open-world")]
    [InlineData("fantasy", "fantasy")]
    [InlineData("scienceFiction", "science-fiction")]
    [InlineData("horror", "horror")]
    [InlineData("sandbox", "sandbox")]
    [InlineData("historical", "historical")]
    [InlineData("stealth", "stealth")]
    [InlineData("warfare", "warfare")]
    [InlineData("drama", "drama")]
    [InlineData("comedy", "comedy")]
    [InlineData("mystery", "mystery")]
    [InlineData("business", "business")]
    [InlineData("solo", "single-player")]
    [InlineData("multiplayer", "multiplayer")]
    [InlineData("coop", "co-operative")]
    [InlineData("splitScreen", "split-screen")]
    [InlineData("mmo", "massively-multiplayer-online-mmo")]
    [InlineData("battleRoyale", "battle-royale")]
    [InlineData("firstPerson", "first-person")]
    [InlineData("thirdPerson", "third-person")]
    [InlineData("topDown", "bird-view-slash-isometric")]
    [InlineData("sideView", "side-view")]
    [InlineData("virtualReality", "virtual-reality")]
    public void A_game_with_any_of_the_tags_counts_once(string id, string slugs)
    {
        var tags = slugs.Split(' ');

        Assert.All(tags, tag => Assert.Equal(1, ValueOf(id, Traits(new() { Tags = [tag] }))));
        Assert.Equal(1, ValueOf(id, Traits(new() { Tags = tags })));
        Assert.Equal(0, ValueOf(id, Traits(new() { Tags = ["something-else"] }), Traits(new()), Game()));
    }

    [Theory]
    [InlineData("shooter tactical", 0)]
    [InlineData("tactical strategy", 1)]
    public void Tactical_alone_does_not_make_a_game_strategy(string slugs, long value) =>
        Assert.Equal(value, ValueOf("strategy", Traits(new() { Tags = slugs.Split(' ') })));

    [Fact]
    public void Series_of_the_same_games_count_once_for_the_collector()
    {
        // 1 is Red Dead and 2 is Red Dead Redemption inside it: with the same games, they are one series.
        var redemption = Traits(new() { Collections = [1, 2] });

        Assert.Equal((0L, 0L), Series());
        Assert.Equal((1L, 0L), Series(redemption, Game()));
        Assert.Equal((2L, 1L), Series(redemption, redemption));
        // Another game only in the outer series makes the two different.
        Assert.Equal((3L, 2L), Series(redemption, redemption, Traits(new() { Collections = [1] })));
        Assert.Equal((2L, 2L), Series(redemption, redemption, Traits(new() { Collections = [3] }), Traits(new() { Collections = [3, 4] })));

        (long, long) Series(params MedalGame[] games) => (ValueOf("seriesFan", games), ValueOf("seriesCollector", games));
    }

    [Fact]
    public void Studios_and_countries_count_once_and_the_favourite_is_the_one_with_most_games()
    {
        MedalGame[] games =
        [
            Traits(new() { Developers = [10, 11], Countries = [620] }),
            Traits(new() { Developers = [10], Countries = [620, 392] }),
            Traits(new() { Developers = [12] }),
            Game(),
        ];

        Assert.Equal((3L, 2L, 2L), (ValueOf("studios", games), ValueOf("favouriteStudio", games), ValueOf("countries", games)));
        Assert.Equal((0L, 0L, 0L), (ValueOf("studios", Game()), ValueOf("favouriteStudio", Game()), ValueOf("countries", Game())));
        Assert.Equal(1, ValueOf("favouriteStudio", games[2]));
    }

    [Theory]
    [InlineData(79.9, 10, 0, 0)]
    [InlineData(80.0, 9, 0, 0)]
    [InlineData(80.0, 10, 1, 0)]
    [InlineData(89.9, 10, 1, 0)]
    [InlineData(90.0, 9, 0, 0)]
    [InlineData(90.0, 10, 1, 1)]
    [InlineData(null, 100, 0, 0)]
    public void Acclaim_needs_enough_votes_and_is_not_rounded(double? rating, int votes, int rated80, int rated90)
    {
        var game = Traits(new() { Rating = rating, Votes = votes });

        Assert.Equal((rated80, rated90), (ValueOf("rated80", game), ValueOf("rated90", game)));
    }

    [Fact]
    public async Task Catalogue_traits_count_once_per_game_and_only_for_their_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var catalog = await AddCatalogGameAsync(story: 600, complete: 3000, traits: new()
        {
            Tags = ["shooter", "open-world", "single-player", "first-person"], Collections = [7],
            Developers = [3], Countries = [620], Rating = 95, Votes = 10,
        });
        var first = await CreateGameAsync(owner, "Doom");
        await LinkAsync(first, catalog, null, GameStatus.Playing);
        await LinkAsync(await CreateGameAsync(owner, "Copy"), catalog, null, GameStatus.Playing);
        // Written by hand, with the same title as a game of the catalogue.
        await CreateGameAsync(owner, "DOOM!");
        await CreateGameAsync(owner, "Without traits");
        await LinkAsync(await CreateGameAsync(owner, "Never read"), await AddCatalogGameAsync(story: 600, complete: 3000), null, GameStatus.Playing);

        var medals = await MedalsAsync(owner);

        Assert.Equal(3L, State(medals["games"]).Value);
        Assert.All(
            ["shooter", "openWorld", "solo", "firstPerson", "seriesFan", "studios", "favouriteStudio", "countries", "rated80", "rated90"],
            id => Assert.Equal((id, 1L), (id, State(medals[id]).Value)));
        Assert.Equal(0L, State(medals["seriesCollector"]).Value);
        Assert.All((await MedalsAsync(other)).Where(medal => medal.Key != "level"), medal => Assert.Equal(0L, State(medal.Value).Value));
    }

    [Fact]
    public void Each_catalogue_medal_counts_up_to_exactly_each_of_its_goals()
    {
        var medals = Medal.All.SkipWhile(medal => medal.Group != "styles").ToList();

        Assert.Equal(40, medals.Count);
        Assert.All(medals, medal =>
        {
            for (var index = 0; index < 8; index++)
            {
                foreach (var (count, tier) in new[] { (medal.Goals[index] - 1, index), (medal.Goals[index], index + 1) })
                {
                    var value = ValueOf(medal.Id, LibraryWith(medal.Id, count));

                    Assert.Equal((medal.Id, (long)count, tier), (medal.Id, value, MedalDto.From(medal, value).Tier));
                }
            }
        });
    }

    [Fact]
    public void Series_that_share_only_some_games_are_two_for_the_collector()
    {
        MedalGame[] games =
        [
            Traits(new() { Collections = [1] }),
            Traits(new() { Collections = [1, 2] }),
            Traits(new() { Collections = [2] }),
        ];

        Assert.Equal((2L, 2L), (ValueOf("seriesFan", games), ValueOf("seriesCollector", games)));
    }

    /// <summary>A library in which the medal of the catalogue counts exactly this much.</summary>
    private static MedalGame[] LibraryWith(string id, int count)
    {
        var numbers = Enumerable.Range(1, count);
        return id switch
        {
            "seriesFan" => numbers.Select(_ => Traits(new() { Collections = [1] })).ToArray(),
            "seriesCollector" => numbers.SelectMany(number => Enumerable.Repeat(Traits(new() { Collections = [number] }), 2)).ToArray(),
            "studios" => numbers.Select(number => Traits(new() { Developers = [number] })).ToArray(),
            "favouriteStudio" => numbers.Select(_ => Traits(new() { Developers = [1] })).ToArray(),
            "countries" => numbers.Select(number => Traits(new() { Countries = [number] })).ToArray(),
            "rated80" => numbers.Select(_ => Traits(new() { Rating = 80, Votes = 10 })).ToArray(),
            "rated90" => numbers.Select(_ => Traits(new() { Rating = 90, Votes = 10 })).ToArray(),
            _ => numbers.Select(_ => Traits(new() { Tags = [TagOf(id)] })).ToArray(),
        };
    }

    private static string TagOf(string id) => id switch
    {
        "shooter" or "strategy" or "indie" or "racing" or "sport" or "fighting" or "fantasy" or "horror" or "sandbox"
            or "historical" or "stealth" or "warfare" or "drama" or "comedy" or "mystery" or "business" or "multiplayer" or "arcade" => id,
        "hackAndSlash" => "hack-and-slash-beat-em-up",
        "cards" => "card-and-board-game",
        "narrative" => "visual-novel",
        "openWorld" => "open-world",
        "scienceFiction" => "science-fiction",
        "solo" => "single-player",
        "coop" => "co-operative",
        "splitScreen" => "split-screen",
        "mmo" => "massively-multiplayer-online-mmo",
        "battleRoyale" => "battle-royale",
        "firstPerson" => "first-person",
        "thirdPerson" => "third-person",
        "topDown" => "bird-view-slash-isometric",
        "sideView" => "side-view",
        "virtualReality" => "virtual-reality",
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "No tag for this medal."),
    };

    private static IEnumerable<string> Common(string group, params string[] ids) => ids.Select(id => $"{id} {group} 3,8,20,50,120,250,500,1000");

    private static IEnumerable<string> Rare(string group, params string[] ids) => ids.Select(id => $"{id} {group} 1,4,10,25,60,120,250,500");

    private static MedalGame Traits(CatalogTraits traits) => Game() with { Traits = traits };

    /// <summary>A Minecraft world with every statistic far above the highest goal.</summary>
    private static string EverythingDone()
    {
        const int huge = 1_000_000_000;
        var kinds = Enumerable.Range(0, 300).ToDictionary(number => $"minecraft:kind_{number}", _ => 10_000);
        foreach (var name in new[] { "diamond_ore", "ancient_debris", "ender_dragon", "wither" })
        {
            kinds[$"minecraft:{name}"] = 10_000;
        }

        var custom = new[]
        {
            "walk_one_cm", "sprint_one_cm", "mob_kills", "jump", "deaths", "swim_one_cm", "boat_one_cm", "horse_one_cm",
            "aviate_one_cm", "climb_one_cm", "damage_dealt", "sleep_in_bed", "traded_with_villager", "animals_bred", "fish_caught",
            "open_chest", "enchant_item", "raid_win", "play_time",
        }.ToDictionary(name => $"minecraft:{name}", _ => huge);
        var stats = new[] { "mined", "crafted", "picked_up", "broken", "killed" }
            .ToDictionary(group => $"minecraft:{group}", _ => kinds);
        stats["minecraft:custom"] = custom;
        return JsonSerializer.Serialize(new { stats, DataVersion = 3955 });
    }

    private static MedalGame Game(int minutes = 0, DateOnly? released = null) =>
        new(minutes, false, new HashSet<string>(), released, false, null, null, false, false);

    private static long ValueOf(string id, params MedalGame[] games) =>
        Medal.All.Single(medal => medal.Id == id).Value(new LibraryFacts(games, new Dictionary<AchievementDifficulty, int>(), 1));

    private async Task<int> AddCatalogGameAsync(int story, int complete, bool isEndless = false, CatalogTraits? traits = null)
    {
        await using var context = CreateContext();
        var game = new CatalogGame
        {
            Id = Random.Shared.Next(1, int.MaxValue), StoryMinutes = story, CompleteMinutes = complete, IsEndless = isEndless, Traits = traits,
            RefreshedAt = DateTime.UtcNow, LengthReadAt = DateTime.UtcNow,
        };
        context.CatalogGames.Add(game);
        await context.SaveChangesAsync(Token);
        return game.Id;
    }

    private async Task LinkAsync(int game, int? catalog, DateOnly? released, GameStatus status)
    {
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(update => update
            .SetProperty(entry => entry.CatalogGameId, catalog)
            .SetProperty(entry => entry.ReleaseDate, released)
            .SetProperty(entry => entry.Status, status), Token);
    }

    private static (long Value, int Tier) State(JsonElement medal) => (medal.GetProperty("value").GetInt64(), medal.GetProperty("tier").GetInt32());

    private async Task<Dictionary<string, JsonElement>> MedalsAsync(User user) =>
        (await ReadAsync(user, "/api/library/medals")).EnumerateArray().ToDictionary(medal => medal.GetProperty("id").GetString()!);

    private async Task<JsonElement> ReadAsync(User user, string uri) =>
        await SendAsync(CreateAuthorizedRequest(HttpMethod.Get, uri, user), HttpStatusCode.OK);

    private async Task<int> CreateGameAsync(User user, string title, params string[] genres)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title, genres });
        return (await SendAsync(request, HttpStatusCode.Created)).GetProperty("id").GetInt32();
    }

    private async Task SetMinutesAsync(User user, int game, int minutes)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours", user);
        request.Content = JsonContent.Create(new { minutes });
        await SendAsync(request, HttpStatusCode.OK);
    }

    private async Task UploadAsync(User user, int game, string? save = null)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        save ??= """{"stats":{"minecraft:custom":{"minecraft:jump":90000}},"DataVersion":3955}""";
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(save)), "file", "game.sav" } };
        await SendAsync(request, HttpStatusCode.Created);
    }

    private async Task<JsonElement> SendAsync(HttpRequestMessage request, HttpStatusCode expected)
    {
        using (request)
        {
            using var response = await Client.SendAsync(request, Token);
            Assert.Equal(expected, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        }
    }
}
