using System.Net.Http;
using System.Reflection;
using GameSphere_desktop.Records;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>What is sent to the site, byte by byte, and that every answer is read.</summary>
public sealed class ApiRequestTests
{
    private const string Key = "gsd_a";

    private static readonly string Game = """
        {"id":7,"title":"Celeste","genres":[],"cardColor":"Sea","status":"Playing","createdAt":"2026-12-01T00:00:00+00:00",
        "updatedAt":"2026-12-01T00:00:00+00:00","playTime":{"sources":[]},"hasOwnCover":false}
        """;

    [Fact]
    public async Task Every_request_has_the_same_json_as_before()
    {
        var handler = new FakeHandler(request => FakeHandler.Json(Answer(request)));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => Key, new ManualClock());
        var token = TestContext.Current.CancellationToken;
        var called = new HashSet<string>();
        var session = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var at = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

        async Task<string> Sent(Task call, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(call))] string what = "")
        {
            called.Add(System.Text.RegularExpressions.Regex.Match(what, @"\.(\w+)\(").Groups[1].Value);
            // The answers are made to be read, and a check of the answer can still refuse one.
            try
            {
                await call;
            }
            catch (ApiException exception) when (exception.Kind == ApiFailure.Server)
            {
                Assert.Fail($"{what} was not read: {exception.InnerException}");
            }

            return handler.Requests[^1].Body;
        }

        Assert.Equal("""{"name":"Sala \u003C1\u003E","platform":"linux"}""", await Sent(api.StartPairingAsync("Sala <1>", "linux", token)));
        Assert.Equal("""{"deviceCode":"abc"}""", await Sent(api.TakeTokenAsync("abc", token)));
        Assert.Equal(
            """{"games":[{"title":"Celeste","steamAppId":504230}]}""",
            await Sent(api.MatchAsync([new GameToMatch("Celeste", 504230)], token)));
        const string imported = """{"games":[{"title":"Celeste","catalogId":5,"steamAppId":null,"minutes":9}]}""";
        Assert.Equal(imported, await Sent(api.ImportAsync([new GameToImport("Celeste", 5, null, 9)], token)));
        Assert.Equal(imported, await Sent(((IStoreSite)api).ImportAsync([new GameToImport("Celeste", 5, null, 9)], token)));
        Assert.Equal(
            """{"startedAt":"2026-12-30T09:00:00+00:00","minutes":30}""", await Sent(api.ReportSessionAsync(7, session, at, 30, token)));
        Assert.Equal(
            """{"key":"22222222-2222-2222-2222-222222222222","endedAt":"2026-12-30T09:00:00+00:00","won":true,"overtime":false,"goals":1,"shots":2,"assists":3,"saves":4,"demos":5,"touches":6,"score":7,"playlist":8,"feats":{"Goal":1},"left":false}""",
            await Sent(api.ReportMatchAsync(7, new MatchResult(session, at, true, false, 1, 2, 3, 4, 5, 6, 7, 8,
                new Dictionary<string, int> { ["Goal"] = 1 }), token)));
        await Sent(api.UploadSaveAsync(7, "a.sav", [1], token));
        await Sent(api.UploadSaveAsync(7, "a.sav", [1], at, token));
        await Sent(api.SendSaveAsync(7, "a.sav", [1], null, token));
        await Sent(api.SavesAsync(7, token));
        await Sent(api.CheckAsync(token));
        await Sent(api.UnlinkAsync(token));
        await Sent(api.SearchCatalogAsync("cel", token));
        Assert.Equal(
            """{"title":"A","description":"d","genres":["rpg"],"releaseDate":"2018-01-25","cardColor":"green","status":"backlog","catalogId":null}""",
            await Sent(api.AddGameAsync(
                new NewGame("A", "d", ["rpg"], new DateOnly(2018, 1, 25), SiteCardColor.Green, SiteGameStatus.Backlog, null), token)));
        await Sent(api.SteamAsync(token));
        await Sent(api.SteamGamesAsync(token));
        Assert.Equal("""{"appIds":[1,2]}""", await Sent(api.ImportSteamAsync([1, 2], token)));
        Assert.Equal(
            """{"subject":"bug","gameId":7,"saveId":null,"message":"m","includeSave":true}""",
            await Sent(api.SendContactAsync(new ContactMessage(ContactSubject.Bug, 7, null, "m", true), token)));
        await Sent(api.PcsAsync(token));
        Assert.Equal("""{"status":"paused"}""", await Sent(api.SetStatusAsync(7, SiteGameStatus.Paused, token)));
        Assert.Equal("""{"color":"pink"}""", await Sent(api.SetColourAsync(7, SiteCardColor.Pink, token)));
        Assert.Equal("""{"score":5,"text":"bom"}""", await Sent(api.SaveReviewAsync(7, 5, "bom", token)));
        Assert.Equal("", await Sent(api.DeleteReviewAsync(7, token)));
        Assert.Equal("""{"minutes":12}""", await Sent(api.SetHoursAsync(7, 12, token)));
        Assert.Equal("""{"source":"epic"}""", await Sent(api.SelectHoursAsync(7, SitePlayTimeSource.Epic, token)));
        await Sent(api.ImportHoursAsync(7, "a.csv", [1], token));
        await Sent(api.ChooseSteamGameAsync(7, 5, token));
        await Sent(api.SetCoverAsync(7, "a.png", [1], token));
        await Sent(api.RemoveGameAsync(7, token));
        await Sent(api.SaveContentAsync(7, 1, token));
        await Sent(api.DeleteSaveAsync(7, 1, token));
        await Sent(api.StorageAsync(token));
        Assert.Equal(
            """{"wins":1,"goals":null,"mvps":null,"saves":null,"shots":null,"assists":2}""",
            await Sent(api.WriteCareerAsync(7, new CareerTotals(1, null, null, null, null, 2), token)));
        await Sent(api.SyncSteamAsync(token));
        Assert.Equal("""{"store":"epic","minutes":5}""", await Sent(api.SendStoreHoursAsync(7, "epic", 5, token)));
        Assert.Equal(
            """{"store":"steam-official","steamAppId":5,"minutes":6}""", await Sent(api.SendOfficialSteamHoursAsync(7, 5, 6, token)));
        await Sent(api.RemoveEpicHoursAsync(token));
        Assert.Equal(
            """{"steamAppId":5,"achievements":[{"name":"A","unlockedAt":null}]}""",
            await Sent(api.SendSteamRecordAsync(7, 5, [new RecordedAchievement("A", null)], token)));
        await Sent(api.LibraryPageAsync(1, token));
        await Sent(api.GameAsync(7, token));
        await Sent(api.AchievementsAsync(7, token));
        await Sent(api.RecentAchievementsAsync(token));
        await Sent(api.GeneralAchievementsAsync(token));
        await Sent(api.MedalsAsync(token));
        await Sent(api.ProgressAsync(token));
        await Sent(api.OwnCoverAsync($"/library/7/cover/{new string('a', 32)}", token));

        // A new call has to be put here.
        var all = typeof(GameSphereApi).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => typeof(Task).IsAssignableFrom(method.ReturnType)).Select(method => method.Name);
        Assert.Empty(all.Except(called));
    }

    private static string Answer(SentRequest request)
    {
        var path = request.Path;
        var post = request.Method == HttpMethod.Post;
        return path switch
        {
            "/api/devices/pairings" => """{"deviceCode":"abc","userCode":"BCDF-GHJK","expiresInSeconds":600,"intervalSeconds":5}""",
            "/api/devices/pairings/token" => $$"""{"token":"gsd_{{new string('a', 43)}}"}""",
            "/api/library/installed/match" => """[{"gameId":null,"match":null,"candidates":[]}]""",
            "/api/library/installed/import" => """[{"gameId":7,"isNew":true}]""",
            "/api/devices/current" => """{"id":1,"name":"Sala","account":{"firstName":"Ana"}}""",
            "/api/catalog/games" => """[{"id":1,"title":"A","genres":[]}]""",
            "/api/library" when post => Game,
            "/api/steam" => """{"isAvailable":true,"isLinked":true,"pendingGames":0}""",
            "/api/steam/games" => """[{"appId":1,"name":"A","minutes":1,"isInLibrary":false}]""",
            "/api/steam/import" => """{"added":1,"skipped":0}""",
            "/api/steam/sync" => """{"updated":1}""",
            "/api/devices" => """[{"id":1,"name":"Sala","platform":"linux","createdAt":"2026-12-01T00:00:00+00:00","lastUsedAt":"2026-12-01T00:00:00+00:00"}]""",
            "/api/library/storage" => """{"usedBytes":1,"quotaBytes":2,"games":[]}""",
            "/api/library/achievements/recent" or "/api/library/achievements/general" or "/api/library/medals" => "[]",
            "/api/library/progress" => """{"xp":1,"level":1,"xpInLevel":1,"xpForNextLevel":2,"completed":0}""",
            _ when path.EndsWith("/career") => """
                {"career":{"totals":{"wins":{"matches":0,"total":0},"goals":{"matches":0,"total":0},"mvps":{"matches":0,"total":0},
                "saves":{"matches":0,"total":0},"shots":{"matches":0,"total":0},"assists":{"matches":0,"total":0},"demos":{"matches":0,"total":0},
                "overtimeWins":{"matches":0,"total":0},"hatTricks":{"matches":0,"total":0},"epicSaves":{"matches":0,"total":0}},"matches":0}}
                """,
            _ when path.Contains("/sessions/") || path.Contains("/matches/") => """{"unlocked":[]}""",
            _ when path.EndsWith("/saves") => post ? """{"unlocked":[]}""" : "[]",
            _ when path.EndsWith("/store-hours") => """{"minutes":5}""",
            _ when path.EndsWith("/steam-record") => """{"earned":[],"ignored":0}""",
            _ when path.EndsWith("/achievements") => """{"total":0,"completed":0,"items":[]}""",
            "/api/library?" => "",
            "/api/library" => """{"items":[],"total":0,"page":1,"pageSize":48}""",
            _ => Game,
        };
    }
}
