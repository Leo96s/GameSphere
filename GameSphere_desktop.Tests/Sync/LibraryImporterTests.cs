using System.Text.Json;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Criteria 101 and 103 to 106.</summary>
public sealed class LibraryImporterTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();
    private readonly FakeLibrary _library = new();
    private readonly LocalState _state;
    private readonly LibraryImporter _importer;

    public LibraryImporterTests()
    {
        _state = new LocalState(_data.Folder, _log);
        _importer = _library.Importer(_state, _log);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    private static FoundGame Found(string title, int? steam = null, int? minutes = null, bool confirm = false) =>
        new(title, confirm ? GameStore.Folder : GameStore.Steam, $"/games/{title}", steam, minutes, confirm);

    private LocalGame Game(string title) => _state.Games.Single(game => game.Title == title);

    private int Count(LocalGameStatus status) => _state.Games.Count(game => game.Status == status);

    /// <summary>What a new run of the app would read.</summary>
    private LocalState Reopened() => new(_data.Folder, _log);

    private void AddKnown(int count)
    {
        var titles = Enumerable.Range(1, count).Select(index => $"Game {index}").ToList();
        titles.ForEach(title => _library.Known(title, int.Parse(title[5..])));
        _state.Merge([.. titles.Select(title => Found(title))]);
    }

    [Fact]
    public async Task Games_go_in_groups_that_the_server_accepts()
    {
        AddKnown(120);

        var summary = await _importer.RunAsync(Token);

        Assert.Equal((120, 0, 0, 0, null), (summary.New, summary.Existing, summary.ToConfirm, summary.Waiting, summary.Failure));
        Assert.Equal(Enumerable.Repeat(20, 6), _library.Sent(FakeLibrary.Match).Select(games => games.Count));
        Assert.Equal([50, 50, 20], _library.Sent(FakeLibrary.Import).Select(games => games.Count));
        Assert.Equal(120, _library.SentTitles(FakeLibrary.Import).Distinct().Count());
        Assert.Equal(120, Reopened().Games.Count(game => game.Status == LocalGameStatus.InLibrary));
    }

    [Fact]
    public async Task Without_games_nothing_is_sent()
    {
        var summary = await _importer.RunAsync(Token);

        Assert.Equal((0, 0, null), (summary.New, summary.Waiting, summary.Failure));
        Assert.Empty(_library.Handler.Requests);
    }

    [Fact]
    public async Task Only_games_without_doubt_go_in_alone()
    {
        var first = FakeLibrary.Entry(10, "Doom", 1993);
        var second = FakeLibrary.Entry(11, "Doom", 2016);
        var match = FakeLibrary.Entry(12, "Tunic", 2022);
        var other = FakeLibrary.Entry(13, "Tunic Demo");
        _library.Known("Celeste", 5, 2018);
        _library.Doubtful("Doom", first, second);
        _library.Known("Tunic", match, other, match);
        _library.Known("Owned folder", 14);
        _library.Owned["Owned folder"] = 77;
        _library.Owned["Owned unknown"] = 78;
        _state.Merge(
        [
            Found("Celeste", 504230, 90), Found("Doom"), Found("Tunic", confirm: true), Found("Nobody knows"),
            Found("Owned folder", confirm: true), Found("Owned unknown", confirm: true),
        ]);

        var summary = await _importer.RunAsync(Token);

        Assert.Equal((1, 2, 3, 0), (summary.New, summary.Existing, summary.ToConfirm, summary.Waiting));
        Assert.Equal(["Celeste", "Owned folder", "Owned unknown"], _library.SentTitles(FakeLibrary.Import));
        Assert.Equal((LocalGameStatus.InLibrary, true, _library.Owned["Celeste"]), (Game("Celeste").Status, Game("Celeste").IsNew, Game("Celeste").GameId));
        Assert.Equal((LocalGameStatus.InLibrary, false, 77), (Game("Owned folder").Status, Game("Owned folder").IsNew, Game("Owned folder").GameId));
        Assert.All(new[] { "Doom", "Tunic", "Nobody knows" }, title => Assert.Equal(LocalGameStatus.ToConfirm, Game(title).Status));
        // With the year to tell them apart.
        Assert.Equal([first, second], Game("Doom").Candidates);
        // The match first, and once.
        Assert.Equal([match, other], Game("Tunic").Candidates);
        Assert.Empty(Game("Nobody knows").Candidates);
        var sent = _library.Sent(FakeLibrary.Import)[0][0];
        Assert.Equal((5, 504230, 90), (sent.GetProperty("catalogId").GetInt32(), sent.GetProperty("steamAppId").GetInt32(), sent.GetProperty("minutes").GetInt32()));
    }

    [Fact]
    public async Task Hours_that_the_pc_does_not_know_are_not_invented()
    {
        _library.Known("Celeste", 5);
        _library.Known("Hades", 6);
        _library.Known("Tunic", 7);
        _state.Merge([Found("Celeste"), Found("Hades", minutes: 12), Found("Tunic", minutes: int.MaxValue)]);

        await _importer.RunAsync(Token);

        var games = _library.Sent(FakeLibrary.Import)[0];
        Assert.False(games[0].TryGetProperty("minutes", out var minutes) && minutes.ValueKind != JsonValueKind.Null);
        Assert.Equal(12, games[1].GetProperty("minutes").GetInt32());
        // More than the server accepts, which would refuse the whole group.
        Assert.False(games[2].TryGetProperty("minutes", out minutes) && minutes.ValueKind != JsonValueKind.Null);
        Assert.Null(Game("Celeste").Minutes);
    }

    [Fact]
    public async Task A_failure_in_the_middle_is_continued_without_repeating()
    {
        AddKnown(120);
        var imports = 0;
        _library.Before = request => request.Path == FakeLibrary.Import && ++imports > 1 ? throw new HttpRequestException("No route.") : null;

        var stopped = await _importer.RunAsync(Token);

        Assert.Equal((50, 70, ApiFailure.Offline), (stopped.New, stopped.Waiting, stopped.Failure));
        var saved = Reopened();
        Assert.Equal(50, saved.Games.Count(game => game.Status == LocalGameStatus.InLibrary));
        Assert.Equal(70, saved.Games.Count(game => game.Status == LocalGameStatus.Waiting));
        var before = _library.Handler.Requests.Count;
        _library.Before = null;

        // As if the app had been opened again.
        var library = _library.Importer(saved, _log);
        var finished = await library.RunAsync(Token);

        Assert.Equal((70, 0, 0, null), (finished.New, finished.Existing, finished.Waiting, finished.Failure));
        var sentAfter = _library.Handler.Requests.Skip(before).Where(request => request.Path == FakeLibrary.Import)
            .SelectMany(FakeLibrary.Games).Select(FakeLibrary.Title).ToList();
        Assert.Equal(70, sentAfter.Count);
        Assert.Equal(70, sentAfter.Distinct().Count());
        Assert.Equal(120, _library.Owned.Count);
    }

    [Fact]
    public async Task An_answer_that_was_lost_does_not_repeat_the_game()
    {
        _library.Known("Celeste", 5);
        _state.Merge([Found("Celeste")]);
        _library.Before = request =>
        {
            if (request.Path == FakeLibrary.Import)
            {
                // The site kept it, but the answer did not arrive.
                _library.Owned.TryAdd("Celeste", 1000);
                throw new HttpRequestException(HttpRequestError.ResponseEnded);
            }

            return null;
        };
        await _importer.RunAsync(Token);
        Assert.Equal(LocalGameStatus.Waiting, Game("Celeste").Status);
        _library.Before = null;

        var summary = await _importer.RunAsync(Token);

        Assert.Equal((0, 1), (summary.New, summary.Existing));
        Assert.Equal((LocalGameStatus.InLibrary, 1000), (Game("Celeste").Status, Game("Celeste").GameId));
    }

    [Fact]
    public async Task Repeating_everything_changes_nothing()
    {
        FoundGame[] found = [Found("Celeste", 504230, 90), Found("Doom"), Found("Unwanted", confirm: true)];
        _library.Known("Celeste", 5);
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993), FakeLibrary.Entry(11, "Doom", 2016));
        _state.Merge(found);
        await _importer.RunAsync(Token);
        await _importer.ConfirmAsync([new Choice(Game("Unwanted").Id, ChoiceKind.Skip)], Token);
        var requests = _library.Handler.Requests.Count;
        var content = File.ReadAllText(_data.Folder.FilePath("state.json"));

        _state.Merge(found);
        var summary = await _importer.RunAsync(Token);

        Assert.Equal((0, 0, 1, 0, null), (summary.New, summary.Existing, summary.ToConfirm, summary.Waiting, summary.Failure));
        Assert.Equal(requests, _library.Handler.Requests.Count);
        Assert.Equal(content, File.ReadAllText(_data.Folder.FilePath("state.json")));
    }

    [Fact]
    public async Task Two_runs_at_once_send_each_game_once()
    {
        AddKnown(30);

        var summaries = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => _importer.RunAsync(Token), Token)));

        Assert.Equal(30, summaries.Sum(summary => summary.New));
        Assert.Equal(30, _library.SentTitles(FakeLibrary.Import).Count);
    }

    [Fact]
    public async Task A_pc_unlinked_on_the_site_loses_its_key_and_keeps_its_games()
    {
        AddKnown(120);
        var imports = 0;
        _library.Before = request => request.Path == FakeLibrary.Import && ++imports > 1 ? FakeHandler.Error(401) : null;

        var summary = await _importer.RunAsync(Token);

        Assert.Equal(ApiFailure.Unauthorized, summary.Failure);
        Assert.Null(_library.Store.Saved);
        Assert.Null(_library.DeviceKey!.Current);
        Assert.Equal((120, 50, 70), (_state.Games.Count, Count(LocalGameStatus.InLibrary), Count(LocalGameStatus.Waiting)));
        Assert.Equal(120, Reopened().Games.Count);
        var requests = _library.Handler.Requests.Count;

        // The old key is not tried again.
        Assert.Equal(ApiFailure.Unauthorized, (await _importer.RunAsync(Token)).Failure);
        Assert.Equal(requests, _library.Handler.Requests.Count);
    }

    [Fact]
    public async Task A_key_that_cannot_be_deleted_is_still_not_used()
    {
        AddKnown(1);
        _library.Before = _ => FakeHandler.Error(401);
        _library.Store.OnDelete = new KeyStoreException("Refused.");

        Assert.Equal(ApiFailure.Unauthorized, (await _importer.RunAsync(Token)).Failure);

        Assert.Null(_library.DeviceKey!.Current);
        Assert.Contains(_log.Entries, entry => entry.Error is KeyStoreException);
    }

    [Theory]
    [InlineData(429, ApiFailure.Limited)]
    [InlineData(503, ApiFailure.Server)]
    [InlineData(500, ApiFailure.Server)]
    [InlineData(302, ApiFailure.Server)]
    [InlineData(0, ApiFailure.Offline)]
    public async Task A_site_in_trouble_leaves_the_games_waiting(int status, ApiFailure expected)
    {
        AddKnown(3);
        _library.Before = _ => status == 0 ? throw new HttpRequestException("No route.") : FakeHandler.Error(status, retryAfter: "30");

        var summary = await _importer.RunAsync(Token);

        Assert.Equal((0, 3, expected), (summary.New, summary.Waiting, summary.Failure));
        Assert.Equal(status == 0 ? null : TimeSpan.FromSeconds(30), summary.RetryAfter);
        Assert.Contains(FakeLibrary.Key, _library.Store.Saved);
        Assert.Equal(3, Reopened().Games.Count(game => game.Status == LocalGameStatus.Waiting));

        _library.Before = null;
        Assert.Equal(3, (await _importer.RunAsync(Token)).New);
    }

    [Theory]
    [InlineData(FakeLibrary.Match)]
    [InlineData(FakeLibrary.Import)]
    public async Task One_refused_game_does_not_stop_the_others(string path)
    {
        AddKnown(20);
        _library.Before = request => request.Path == path && FakeLibrary.Games(request).Any(game => FakeLibrary.Title(game) == "Game 13")
            ? FakeHandler.Error(400, "catalog_game_not_found")
            : null;

        var summary = await _importer.RunAsync(Token);

        Assert.Equal((19, 1, 0, null), (summary.New, summary.ToConfirm, summary.Waiting, summary.Failure));
        Assert.Equal(LocalGameStatus.ToConfirm, Game("Game 13").Status);
        Assert.DoesNotContain("Game 13", _library.Owned.Keys);
        Assert.Equal(19, _library.Owned.Count);
        Assert.Equal(LocalGameStatus.ToConfirm, Reopened().Games.Single(game => game.Title == "Game 13").Status);
    }

    /// <summary>The server only cleans the null character of the titles of the catalogue, so a tab can arrive.</summary>
    [Fact]
    public async Task A_strange_title_of_the_catalogue_does_not_stop_the_others()
    {
        _library.Known("Celeste", 5);
        _library.Doubtful("Odd", FakeLibrary.Entry(9, "Odd\tName"));
        _state.Merge([Found("Celeste"), Found("Odd")]);

        await _importer.RunAsync(Token);

        Assert.Equal(LocalGameStatus.InLibrary, Game("Celeste").Status);
    }

    [Fact]
    public async Task The_person_chooses_what_each_game_is()
    {
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993), FakeLibrary.Entry(11, "Doom", 2016));
        _library.Doubtful("Prey", FakeLibrary.Entry(20, "Prey", 2006), FakeLibrary.Entry(21, "Prey", 2017));
        _state.Merge([Found("Doom", minutes: 5), Found("Prey"), Found("Unwanted", confirm: true), Found("Later", confirm: true)]);
        await _importer.RunAsync(Token);
        Assert.Empty(_library.Sent(FakeLibrary.Import));

        await _importer.ConfirmAsync(
        [
            new Choice(Game("Doom").Id, ChoiceKind.Candidate, 11), new Choice(Game("Prey").Id, ChoiceKind.NameOnly),
            new Choice(Game("Unwanted").Id, ChoiceKind.Skip),
        ], Token);

        var sent = Assert.Single(_library.Sent(FakeLibrary.Import));
        Assert.Equal(["Doom", "Prey"], sent.Select(FakeLibrary.Title));
        Assert.Equal((11, 5), (sent[0].GetProperty("catalogId").GetInt32(), sent[0].GetProperty("minutes").GetInt32()));
        Assert.False(sent[1].TryGetProperty("catalogId", out var catalogId) && catalogId.ValueKind != JsonValueKind.Null);
        Assert.Equal(
            [LocalGameStatus.InLibrary, LocalGameStatus.InLibrary, LocalGameStatus.Skipped, LocalGameStatus.ToConfirm],
            _state.Games.Select(game => game.Status));
        Assert.EndsWith("/co11.jpg", Game("Doom").CoverUrl);
        Assert.Null(Game("Prey").CoverUrl);
        // A choice is not asked about again.
        Assert.Single(_library.Sent(FakeLibrary.Match));
    }

    [Fact]
    public async Task A_skipped_game_can_be_added_later()
    {
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993));
        _state.Merge([Found("Doom")]);
        await _importer.RunAsync(Token);
        await _importer.ConfirmAsync([new Choice(Game("Doom").Id, ChoiceKind.Skip)], Token);
        Assert.Equal(LocalGameStatus.Skipped, Reopened().Games[0].Status);

        await _importer.ConfirmAsync([new Choice(Game("Doom").Id, ChoiceKind.Candidate, 10)], Token);

        Assert.Equal(LocalGameStatus.InLibrary, Game("Doom").Status);
    }

    [Fact]
    public async Task A_choice_made_without_a_connection_is_kept()
    {
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993), FakeLibrary.Entry(11, "Doom", 2016));
        _state.Merge([Found("Doom")]);
        await _importer.RunAsync(Token);
        _library.Before = _ => throw new HttpRequestException("No route.");

        await _importer.ConfirmAsync([new Choice(Game("Doom").Id, ChoiceKind.Candidate, 11)], Token);

        var saved = Reopened();
        Assert.Equal(LocalGameStatus.Waiting, saved.Games[0].Status);
        _library.Before = null;
        await _library.Importer(saved, _log).RunAsync(Token);
        Assert.Equal(LocalGameStatus.InLibrary, saved.Games[0].Status);
        Assert.Equal(11, _library.Sent(FakeLibrary.Import)[^1][0].GetProperty("catalogId").GetInt32());
        Assert.Single(_library.Sent(FakeLibrary.Match));
    }

    [Fact]
    public async Task An_impossible_choice_changes_nothing()
    {
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993));
        _state.Merge([Found("Doom"), Found("Other", confirm: true)]);
        await _importer.RunAsync(Token);
        var requests = _library.Handler.Requests.Count;
        var doom = Game("Doom").Id;

        foreach (var wrong in new[]
        {
            new Choice(doom, ChoiceKind.Candidate, 999), new Choice(doom, ChoiceKind.Candidate), new Choice(Guid.NewGuid(), ChoiceKind.NameOnly),
        })
        {
            await Assert.ThrowsAsync<ArgumentException>(
                () => _importer.ConfirmAsync([new Choice(Game("Other").Id, ChoiceKind.Skip), wrong], Token));
        }

        Assert.Equal([LocalGameStatus.ToConfirm, LocalGameStatus.ToConfirm], _state.Games.Select(game => game.Status));
        Assert.Equal(requests, _library.Handler.Requests.Count);
    }

    [Fact]
    public async Task Stopping_keeps_what_was_already_sent()
    {
        AddKnown(120);
        using var stop = new CancellationTokenSource();
        var imports = 0;
        _library.Before = request =>
        {
            if (request.Path == FakeLibrary.Import && ++imports == 2)
            {
                stop.Cancel();
                throw new OperationCanceledException(stop.Token);
            }

            return null;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _importer.RunAsync(stop.Token));

        Assert.Equal(50, Reopened().Games.Count(game => game.Status == LocalGameStatus.InLibrary));
        _library.Before = null;
        Assert.Equal(70, (await _importer.RunAsync(Token)).New);
    }

    [Fact]
    public async Task No_request_carries_a_save_or_says_where_the_game_is()
    {
        // A game with a save next to it, which must never be read or sent.
        var folder = Directory.CreateDirectory(_data.Folder.FilePath("Celeste")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "save.dat"), "THE-SAVE-OF-THE-PERSON", Token);
        _library.Known("Celeste", 5);
        _library.Doubtful("Doom", FakeLibrary.Entry(10, "Doom", 1993));
        _state.Merge([Found("Celeste", 504230, 90) with { Path = folder }, Found("Doom")]);
        await _importer.RunAsync(Token);
        await _importer.ConfirmAsync([new Choice(Game("Doom").Id, ChoiceKind.Candidate, 10)], Token);

        Assert.NotEmpty(_library.Handler.Requests);
        Assert.All(_library.Handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Contains(request.Path, new[] { FakeLibrary.Match, FakeLibrary.Import });
            Assert.DoesNotContain("save", request.Body, StringComparison.OrdinalIgnoreCase);
            Assert.All(
                FakeLibrary.Games(request).SelectMany(game => game.EnumerateObject()),
                field => Assert.Contains(field.Name, new[] { "title", "catalogId", "steamAppId", "minutes" }));
        });
    }

    [Fact]
    public async Task The_key_is_not_in_the_files_of_an_import()
    {
        var log = new FileErrorLog(_data.Folder, _library.Clock);
        AddKnown(3);
        _library.Before = _ => throw new HttpRequestException(FakeLibrary.Key);
        await _library.Importer(_state, log).RunAsync(Token);

        Assert.Equal(["app.log", "state.json"], _data.Files.Select(file => Path.GetFileName(file)).Order());
        Assert.Empty(_data.FilesWith(FakeLibrary.Key));
    }
}
