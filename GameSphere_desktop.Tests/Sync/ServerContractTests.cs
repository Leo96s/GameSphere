using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>
/// The names of the fields on both sides. The server is another program that this one cannot reference, so its real
/// types are read from the source in the same repository.
/// </summary>
public sealed partial class ServerContractTests
{
    private static readonly string Server = File.ReadAllText(Source("InstalledGames/InstalledGameDtos.cs"))
        + File.ReadAllText(Source("Devices/DeviceDtos.cs"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Source(string file, [CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "GameSphere_backend", "Features", file);

    /// <summary>The fields of a record of the server, as they are in JSON.</summary>
    private static string[] Record(string name)
    {
        var found = Regex.Match(Server, $@"record {name}\(([^;]*)\);");
        Assert.True(found.Success, $"The server has no record {name}.");
        return [.. LastWord().Matches(found.Groups[1].Value).Select(word => JsonNamingPolicy.CamelCase.ConvertName(word.Groups[1].Value)).Order()];
    }

    /// <summary>The fields that a request of the server reads, with those of its base.</summary>
    private static string[] Request(string name)
    {
        var found = Regex.Match(Server, $@"class {name} : (\w+)\s*\{{(.*?)\n\}}", RegexOptions.Singleline);
        Assert.True(found.Success, $"The server has no class {name}.");
        var own = Property().Matches(found.Groups[2].Value).Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Groups[1].Value));
        return [.. own.Concat(found.Groups[1].Value == "InstalledGame" ? Request("InstalledGame") : []).Order()];
    }

    private static string[] Fields(Type type) =>
        [.. type.GetProperties().Where(field => field.Name != "EqualityContract").Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Name)).Order()];

    private static string[] Names(JsonElement json) => [.. json.EnumerateObject().Select(field => field.Name).Order()];

    [Fact]
    public void Answers_have_the_same_fields()
    {
        Assert.Equal(Record("PairingStartedDto"), Fields(typeof(PairingStarted)));
        Assert.Equal(Record("CatalogMatchDto"), Fields(typeof(CatalogMatch)));
        Assert.Equal(Record("InstalledMatchDto"), Fields(typeof(MatchedGame)));
        Assert.Equal(Record("InstalledImportDto"), Fields(typeof(ImportedGame)));
        Assert.Equal(["token"], Record("DeviceTokenDto"));
        // The app does not need the rest.
        Assert.Subset(Record("CurrentDeviceDto").ToHashSet(), Fields(typeof(LinkedPc)).ToHashSet());
        Assert.Equal(Record("DeviceAccountDto"), Fields(typeof(SiteAccount)));
    }

    [Fact]
    public void Steam_the_catalogue_and_the_pcs_have_the_same_fields()
    {
        var server = string.Concat(
            new[] { "Catalog/CatalogGameDetails.cs", "Steam/SteamDtos.cs", "Devices/DeviceDtos.cs" }
                .Select(file => File.ReadAllText(Source(file))));
        foreach (var (name, type) in new (string, Type)[]
        {
            ("CatalogGameDto", typeof(SiteCatalogGame)), ("SteamStatusDto", typeof(SiteSteam)), ("SteamGameDto", typeof(SteamOwnedGame)),
            ("SteamImportDto", typeof(SteamImported)), ("DeviceDto", typeof(SitePc)),
        })
        {
            var found = Regex.Match(server, $@"record {name}\(([^)]*)\)");
            Assert.True(found.Success, $"The server has no record {name}.");
            var fields = LastWord().Matches(found.Groups[1].Value)
                .Select(word => JsonNamingPolicy.CamelCase.ConvertName(word.Groups[1].Value));
            Assert.Equal(fields.Order(), Fields(type));
        }
    }

    [Fact]
    public void What_is_sent_of_a_new_game_and_of_a_message_has_the_same_fields()
    {
        foreach (var (file, name, type) in new (string, string, Type)[]
        {
            ("Library/LibraryRequests.cs", "LibraryEntryRequest", typeof(NewGame)),
            ("Contact/ContactRequest.cs", "ContactRequest", typeof(ContactMessage)),
        })
        {
            var found = Regex.Match(File.ReadAllText(Source(file)), $@"class {name} : IValidatableObject\s*\{{(.*?)\n\}}", RegexOptions.Singleline);
            Assert.True(found.Success, $"The server has no class {name}.");
            var fields = Property().Matches(found.Groups[1].Value)
                .Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Groups[1].Value));
            Assert.Equal(fields.Order(), Fields(type));
        }
    }

    [Fact]
    public void What_is_read_of_the_account_has_the_same_fields()
    {
        var server = string.Concat(
            new[] { "Library/LibraryEntryDto.cs", "Achievements/AchievementDtos.cs", "Achievements/GeneralAchievements.cs", "Medals/Medal.cs",
                "Catalog/GameLength.cs" }.Select(file => File.ReadAllText(Source(file))));
        foreach (var (name, type) in new (string, Type)[]
        {
            ("PlayTimeSourceDto", typeof(SitePlayTimeRecord)), ("PlayTimeDto", typeof(SiteGameHours)), ("ReviewDto", typeof(SiteReview)),
            ("GameProgressDto", typeof(SiteCardProgress)), ("GameLengthDto", typeof(SiteGameLength)), ("CatalogAddOn", typeof(SiteAddOn)),
            ("AchievementDto", typeof(SiteAchievement)), ("SteamTextDto", typeof(SiteText)), ("SteamAchievementDto", typeof(SiteSteamAchievement)),
            ("GameAchievementsDto", typeof(SiteGameAchievements)), ("PlayerProgressDto", typeof(SiteProgress)), ("MedalDto", typeof(SiteMedal)),
            ("GeneralGoalDto", typeof(SiteGoal)), ("GeneralAchievementDto", typeof(SiteGeneralAchievement)),
        })
        {
            var found = Regex.Match(server, $@"record {name}\(([^)]*)\)");
            Assert.True(found.Success, $"The server has no record {name}.");
            var fields = LastWord().Matches(Regex.Replace(found.Groups[1].Value, @" = \w+", ""))
                .Select(word => JsonNamingPolicy.CamelCase.ConvertName(word.Groups[1].Value));
            Assert.Equal(fields.Order(), Fields(type));
        }
    }

    [Fact]
    public void The_space_of_the_saves_has_the_same_fields()
    {
        var saves = File.ReadAllText(Source("Saves/SaveDtos.cs"));
        foreach (var (name, type) in new (string, Type)[] { ("StorageDto", typeof(SiteStorage)), ("GameStorageDto", typeof(SiteGameStorage)) })
        {
            var found = Regex.Match(saves, $@"record {name}\(([^)]*)\)");
            Assert.True(found.Success, $"The server has no record {name}.");
            var fields = LastWord().Matches(found.Groups[1].Value).Select(word => JsonNamingPolicy.CamelCase.ConvertName(word.Groups[1].Value));
            Assert.Equal(fields.Order(), Fields(type));
        }
    }

    [Fact]
    public async Task Changes_have_the_same_fields()
    {
        var server = File.ReadAllText(Source("Library/LibraryRequests.cs"));
        const string game = """
            {"id":3,"title":"Celeste","genres":[],"cardColor":"sea","status":"paused","playTime":{"minutes":null,"sources":[]},
            "createdAt":"2026-12-01T00:00:00Z","updatedAt":"2026-12-01T00:00:00Z","hasOwnCover":false}
            """;
        var handler = new FakeHandler(_ => FakeHandler.Json(game));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

        await api.SetStatusAsync(3, SiteGameStatus.Paused, Token);
        await api.SetColourAsync(3, SiteCardColor.Sea, Token);
        await api.SaveReviewAsync(3, 8, "Good.", Token);
        await api.SetHoursAsync(3, 60, Token);
        await api.SelectHoursAsync(3, SitePlayTimeSource.Pc, Token);

        var names = new[] { "SetStatusRequest", "SetColorRequest", "ReviewRequest", "SetPlayTimeRequest", "SelectPlayTimeRequest" };
        foreach (var (name, request) in names.Zip(handler.Requests))
        {
            var found = Regex.Match(server, $@"class {name}\b[^{{]*\{{(.*?)\n\}}", RegexOptions.Singleline);
            Assert.True(found.Success, $"The server has no class {name}.");
            var fields = Property().Matches(found.Groups[1].Value).Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Groups[1].Value));
            Assert.Equal(fields.Order(), Names(JsonDocument.Parse(request.Body).RootElement));
        }
    }

    [Fact]
    public async Task Requests_have_the_same_fields()
    {
        var handler = new FakeHandler(request => FakeHandler.Json(request.Path switch
        {
            "/api/devices/pairings" => """{"deviceCode":"a","userCode":"BCDF-GHJK","expiresInSeconds":600,"intervalSeconds":5}""",
            "/api/devices/pairings/token" => """{"token":"gsd_a"}""",
            FakeLibrary.Match => """[{"gameId":null,"match":null,"candidates":[]}]""",
            _ => """[{"gameId":1,"isNew":true}]""",
        }));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

        await api.StartPairingAsync("My PC", "linux", Token);
        await api.TakeTokenAsync("a", Token);
        await api.MatchAsync([new GameToMatch("Celeste", 1)], Token);
        await api.ImportAsync([new GameToImport("Celeste", 1, 2, 3)], Token);

        var sent = handler.Requests.Select(request => JsonDocument.Parse(request.Body).RootElement).ToList();
        Assert.Equal(Request("StartPairingRequest"), Names(sent[0]));
        Assert.Equal(["deviceCode"], Names(sent[1]));
        Assert.Matches(@"class PairingTokenRequest\s*\{[^}]*DeviceCode \{", Server);
        Assert.Equal(Request("MatchInstalledRequest"), Names(sent[2]));
        Assert.Equal(Request("InstalledGame"), Names(sent[2].GetProperty("games")[0]));
        Assert.Equal(Request("ImportInstalledRequest"), Names(sent[3]));
        Assert.Equal(Request("ImportedGame"), Names(sent[3].GetProperty("games")[0]));
    }

    [Fact]
    public async Task Sessions_and_saves_have_the_same_fields()
    {
        var server = File.ReadAllText(Source("PlaySessions/PlaySessionDtos.cs"));
        var handler = new FakeHandler(request => FakeHandler.Json(request.Method == HttpMethod.Get ? "[]" : """{"unlocked":[]}"""));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

        await api.ReportSessionAsync(3, Guid.Empty, DateTimeOffset.UnixEpoch, 5, Token);
        await api.UploadSaveAsync(3, "slot.sav", "data"u8.ToArray(), Token);
        await api.SavesAsync(3, Token);

        var sent = handler.Requests;
        var fields = Regex.Matches(server, @"public [\w<>?]+ (\w+) \{ get; set; \}").Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Groups[1].Value));
        Assert.Equal(fields.Order(), Names(JsonDocument.Parse(sent[0].Body).RootElement));
        Assert.Equal((HttpMethod.Put, $"/api/library/3/sessions/{Guid.Empty}"), (sent[0].Method, sent[0].Path));
        Assert.Equal((HttpMethod.Post, "/api/library/3/saves"), (sent[1].Method, sent[1].Path));
        Assert.Contains("name=file;", sent[1].Body);
        Assert.Contains("IFormFile file", File.ReadAllText(Source("Saves/SaveFilesController.cs")));
        Assert.Equal((HttpMethod.Get, "/api/library/3/saves"), (sent[2].Method, sent[2].Path));
        Assert.Subset(
            new HashSet<string>(["id", "version", "fileName", "sizeBytes", "uploadedAt", "reader", "metrics"]),
            Fields(typeof(ServerSave)).ToHashSet());
    }

    /// <summary>A file that the server refuses is never chosen by the app.</summary>
    [Fact]
    public void The_refused_signatures_are_the_ones_of_the_server()
    {
        var inspector = File.ReadAllText(Source("Saves/SaveFileInspector.cs"));
        var list = Regex.Match(inspector, @"RefusedSignatures =\s*\[(.*?)\n    \];", RegexOptions.Singleline).Groups[1].Value;
        var signatures = Regex.Matches(list, @"\[(0x[^\]]*)\]|""([^""]*)""u8")
            .Select(found => found.Groups[2].Success
                ? System.Text.Encoding.ASCII.GetBytes(found.Groups[2].Value)
                : found.Groups[1].Value.Split(',').Select(value => Convert.ToByte(value.Trim(), 16)).ToArray())
            .ToList();

        Assert.Equal(9, signatures.Count);
        Assert.All(signatures, signature => Assert.True(SaveRules.IsRefused([.. signature, 0])));
        Assert.False(SaveRules.IsRefused("data"u8));
    }

    [Fact]
    public void Groups_have_the_largest_size_that_the_server_takes()
    {
        var sizes = Regex.Matches(Server, @"const int MaxGames = (\d+);").Select(size => int.Parse(size.Groups[1].Value));

        Assert.Equal([GameSphereApi.MaxMatched, GameSphereApi.MaxImported], sizes);
    }

    /// <summary>An answer as the controller writes it.</summary>
    [Fact]
    public async Task A_real_answer_is_read_whole()
    {
        const string answer = """
            [{"gameId":12,"match":{"catalogId":5,"title":"Celeste","coverUrl":"https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co5.jpg","releaseYear":2018},"candidates":[]},
             {"gameId":null,"match":null,"candidates":[{"catalogId":6,"title":"Doom","coverUrl":null,"releaseYear":null}]}]
            """;
        var api = new GameSphereApi(new FakeHandler(_ => FakeHandler.Json(answer)), ServerAddress.Default, () => "gsd_a", new ManualClock());

        var games = await api.MatchAsync([new GameToMatch("Celeste", 504230), new GameToMatch("Doom", null)], Token);

        Assert.Equal(12, games[0].GameId);
        Assert.Equal(new CatalogMatch(5, "Celeste", "https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co5.jpg", 2018), games[0].Match);
        Assert.Equal((null, null), (games[1].GameId, games[1].Match));
        Assert.Equal(new CatalogMatch(6, "Doom", null, null), Assert.Single(games[1].Candidates));
    }

    [GeneratedRegex(@"(\w+)\s*(?:,|$)")]
    private static partial Regex LastWord();

    [GeneratedRegex(@"public [\w<>?]+ (\w+) \{ get; set; \}")]
    private static partial Regex Property();
}
