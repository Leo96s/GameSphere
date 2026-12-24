using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Games outside the stores: nothing of them leaves the PC before the person says that they are games.</summary>
public sealed class ValidationTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();
    private readonly FakeLibrary _library = new();
    private readonly LocalState _state;

    public ValidationTests() => _state = new LocalState(_data.Folder, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    private static FoundGame Loose(string title, string? path = null) => new(title, GameStore.Folder, path ?? $"/games/{title}", null, null, true);

    private LocalState Reopened() => new(_data.Folder, _log);

    [Fact]
    public async Task A_game_outside_the_stores_waits_to_be_validated_and_its_name_is_not_sent()
    {
        _library.Known("Secret folder", 5);
        _state.Merge([Loose("Secret folder")]);

        var summary = await _library.Importer(_state, _log).RunAsync(Token);

        Assert.Equal(LocalGameStatus.ToValidate, Assert.Single(_state.Games).Status);
        Assert.Equal(LocalGameStatus.ToValidate, Assert.Single(Reopened().Games).Status);
        Assert.Empty(_library.Handler.Requests);
        Assert.Equal((0, 0), (summary.Waiting, summary.ToConfirm));
    }

    [Fact]
    public void A_new_search_does_not_validate_it_and_a_store_that_has_it_does()
    {
        _state.Merge([Loose("Hades", "/games/Hades")]);
        _state.Merge([Loose("Hades", "/games/Hades")]);
        Assert.Equal(LocalGameStatus.ToValidate, Assert.Single(_state.Games).Status);

        _state.Merge([new FoundGame("Hades", GameStore.Epic, "/epic/Hades", null, 90, false)]);

        var game = Assert.Single(_state.Games);
        Assert.Equal((LocalGameStatus.Waiting, GameStore.Epic, "/epic/Hades", 90), (game.Status, game.Store, game.Path, game.Minutes!.Value));
    }

    [Fact]
    public void Games_of_the_old_file_that_were_not_confirmed_wait_to_be_validated_and_the_others_stay()
    {
        File.WriteAllText(_data.Folder.FilePath("state.json"), """
            { "version": 1, "settings": { "language": null, "address": "http://localhost:8080", "folders": [] }, "games": [
              { "id": "10000000-0000-0000-0000-000000000001", "title": "Doubt", "store": "folder", "path": "/a", "steamAppId": null,
                "minutes": null, "needsConfirmation": true, "status": "toConfirm",
                "candidates": [ { "catalogId": 1, "title": "Doubt", "coverUrl": null, "releaseYear": null } ] },
              { "id": "10000000-0000-0000-0000-000000000002", "title": "Unsent", "store": "folder", "path": "/b", "steamAppId": null,
                "minutes": null, "needsConfirmation": true, "status": "waiting" },
              { "id": "10000000-0000-0000-0000-000000000003", "title": "Chosen", "store": "folder", "path": "/c", "steamAppId": null,
                "minutes": null, "needsConfirmation": true, "status": "waiting", "isDecided": true },
              { "id": "10000000-0000-0000-0000-000000000004", "title": "Added", "store": "folder", "path": "/d", "steamAppId": null,
                "minutes": null, "needsConfirmation": true, "status": "inLibrary", "gameId": 7 },
              { "id": "10000000-0000-0000-0000-000000000005", "title": "Refused", "store": "folder", "path": "/e", "steamAppId": null,
                "minutes": null, "needsConfirmation": true, "status": "skipped" },
              { "id": "10000000-0000-0000-0000-000000000006", "title": "Store", "store": "epic", "path": "/f", "steamAppId": null,
                "minutes": null, "needsConfirmation": false, "status": "toConfirm" }
            ] }
            """);

        var games = Reopened().Games;

        Assert.Equal(
            [LocalGameStatus.ToValidate, LocalGameStatus.ToValidate, LocalGameStatus.Waiting, LocalGameStatus.InLibrary,
                LocalGameStatus.Skipped, LocalGameStatus.ToConfirm],
            games.Select(game => game.Status));
        // They came from a name that nobody confirmed.
        Assert.Empty(games[0].Candidates);
        Assert.False(File.Exists(_data.Folder.FilePath("state.json.bad")));
    }

    [Fact]
    public async Task A_game_of_the_library_outside_the_stores_is_sent_again_after_linking_again()
    {
        _library.Known("Added", 5);
        File.WriteAllText(_data.Folder.FilePath("state.json"), """
            { "version": 1, "settings": { "language": null, "address": "http://localhost:8080", "folders": [] }, "games": [
              { "id": "10000000-0000-0000-0000-000000000001", "title": "Added", "store": "folder", "path": "/a", "steamAppId": null,
                "minutes": null, "needsConfirmation": false, "status": "waiting", "isValidated": true } ] }
            """);
        var state = Reopened();
        await _library.Importer(state, _log).RunAsync(Token);
        Assert.Equal(LocalGameStatus.InLibrary, state.Games[0].Status);

        state.ForgetLibrary();
        state.Save();

        Assert.Equal(LocalGameStatus.Waiting, Reopened().Games[0].Status);
    }
}
