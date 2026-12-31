using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameSphere_desktop.Records;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The request of the record, as the app really writes it, against the source of the server.</summary>
public sealed class SteamRecordContractIndependentTests
{
    private static string Source(string file, [CallerFilePath] string here = "") => File.ReadAllText(
        Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "GameSphere_backend", "Features", file));

    private static string[] Fields(string name)
    {
        var found = Regex.Match(Source("Steam/SteamRecordDtos.cs"), $@"class {name}\s*\{{(.*?)\n\}}", RegexOptions.Singleline);
        Assert.True(found.Success);
        return [.. Regex.Matches(found.Groups[1].Value, @"public [\w<>?]+ (\w+) \{ get; set; \}")
            .Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Groups[1].Value)).Order()];
    }

    private static GameSphereApi Api(FakeHandler handler)
    {
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        return new GameSphereApi(handler, address, () => FakeLibrary.Key, new ManualClock());
    }

    [Fact]
    public async Task The_request_has_the_path_and_the_fields_that_the_server_reads_and_nothing_else()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("""{"earned":[{"id":3,"xp":50,"metric":"steam","source":"app"}],"ignored":1}"""));

        var answer = await Api(handler).SendSteamRecordAsync(
            12, 990_001, [new("A", DateTimeOffset.FromUnixTimeSeconds(1_600_000_000)), new("B", null)], TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Put, "/api/library/12/steam-record"), (request.Method, request.Path));
        Assert.Contains("[HttpPut(\"{id:int}/steam-record\")]", Source("Steam/SteamRecordController.cs"));
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(Fields("SteamRecordRequest"), body.RootElement.EnumerateObject().Select(field => field.Name).Order());
        Assert.All(body.RootElement.GetProperty("achievements").EnumerateArray(), item =>
            Assert.Equal(Fields("SteamRecordAchievement"), item.EnumerateObject().Select(field => field.Name).Order()));
        var earned = Assert.Single(answer.Earned);
        Assert.Equal((3, 50, "steam"), (earned.Id, earned.Xp, earned.Metric));
        Assert.Equal(1, answer.Ignored);
    }

    [Fact]
    public async Task An_older_server_is_a_failure_that_is_neither_a_lost_key_nor_an_answer_about_the_number()
    {
        var error = await Assert.ThrowsAsync<ApiException>(() => Api(new FakeHandler(_ => FakeHandler.Error(404)))
            .SendSteamRecordAsync(12, 990_001, [new("A", null)], TestContext.Current.CancellationToken));

        Assert.NotEqual(ApiFailure.Unauthorized, error.Kind);
        Assert.NotEqual("steam_app_mismatch", error.Code);
    }

    [Theory]
    [InlineData("Achievements/AchievementDtos.cs", "GameAchievementsDto", typeof(SiteGameAchievements))]
    [InlineData("Achievements/AchievementDtos.cs", "AchievementDto", typeof(SiteAchievement))]
    [InlineData("Library/LibraryEntryDto.cs", "GameProgressDto", typeof(SiteCardProgress))]
    [InlineData("Steam/SteamRecordDtos.cs", "SteamRecordDto", typeof(SteamRecordAnswer))]
    public void What_the_server_answers_has_the_fields_the_app_reads(string file, string name, Type type)
    {
        var found = Regex.Match(Source(file), $@"record {name}\(([^)]*)\)");
        Assert.True(found.Success);
        var server = Regex.Matches(found.Groups[1].Value, @"(\w+)(?: = \w+)?\s*(?:,|$)").Select(word => word.Groups[1].Value);

        Assert.Equal(server.Order(), type.GetProperties().Select(field => field.Name).Where(field => field != "EqualityContract").Order());
    }
}
