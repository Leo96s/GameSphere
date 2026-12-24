using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

public sealed class LocalStateTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string StatePath => _data.Folder.FilePath("state.json");

    public void Dispose() => _data.Dispose();

    private LocalState Open() => new(_data.Folder, _log);

    private static FoundGame Found(
        string title, GameStore store = GameStore.Steam, string? path = null, int? steam = null, int? minutes = null, bool confirm = false,
        bool isProgram = false) =>
        new(title, store, path ?? $"/games/{title}", steam, minutes, confirm, isProgram);

    [Fact]
    public void A_first_run_starts_empty()
    {
        var state = Open();

        Assert.Empty(state.Games);
        Assert.Equal("http://localhost:8080", state.Settings.Address.ToString());
        Assert.Null(state.Settings.Language);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void A_state_written_before_the_work_in_the_background_opens_whole()
    {
        File.WriteAllText(StatePath, """
            {"version":1,"settings":{"address":"http://localhost:8080","folders":[],"hasSearched":true},"games":[
              {"id":"6f0c1b7e-7f53-4c55-9a37-0b0f6c2a4f11","title":"Celeste","store":"steam","path":"/games/celeste","steamAppId":1,
               "minutes":5,"needsConfirmation":false,"status":"inLibrary","isProgram":false,"gameId":7,"isNew":true,"candidates":[]}]}
            """);

        var game = Assert.Single(Open().Games);

        Assert.Equal((7, "Celeste"), (game.GameId, game.Title));
        Assert.Null(game.SaveChoice);
        Assert.Null(game.SaveHash);
        Assert.Null(game.SaveQuestion);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task Everything_is_remembered()
    {
        var library = new FakeLibrary();
        library.Known("Celeste", 5, 2018);
        library.Doubtful("Doom", FakeLibrary.Entry(6, "Doom", 1993), FakeLibrary.Entry(7, "Doom", 2016));
        var state = Open();
        Assert.True(ServerAddress.TryParse("https://games.example.com:8443", out var address));
        state.Settings = new AppSettings("en", address, ["/mnt/games", "D:\\Jogos é"], HasSearched: true);
        state.Merge([Found("Celeste", steam: 504230, minutes: 90), Found("Doom", GameStore.Epic), Found("Pasta", GameStore.Heroic, confirm: true)]);
        await library.Importer(state, _log).RunAsync(Token);

        var again = Open();

        Assert.Equal(("en", address), (again.Settings.Language, again.Settings.Address));
        Assert.Equal(["/mnt/games", "D:\\Jogos é"], again.Settings.Folders);
        Assert.True(again.Settings.HasSearched);
        Assert.Equal(state.Games.Select(Describe), again.Games.Select(Describe));
        var celeste = again.Games[0];
        Assert.Equal(("Celeste", GameStore.Steam, "/games/Celeste", 504230, 90), (celeste.Title, celeste.Store, celeste.Path, celeste.SteamAppId, celeste.Minutes));
        Assert.Equal((LocalGameStatus.InLibrary, library.Owned["Celeste"], true), (celeste.Status, celeste.GameId, celeste.IsNew));
        Assert.EndsWith("/co5.jpg", celeste.CoverUrl);
        Assert.Equal([1993, 2016], again.Games[1].Candidates.Select(candidate => candidate.ReleaseYear));

        static string Describe(LocalGame game) => $"{game with { Candidates = [] }} {string.Join('|', game.Candidates)}";
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("\0\0\0\0")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"settings":null,"games":[]}""")]
    [InlineData("""{"version":1,"settings":{"address":"http://localhost:8080","folders":[]},"games":[null]}""")]
    [InlineData("""{"version":1,"settings":{"address":5,"folders":[]},"games":[]}""")]
    [InlineData("""{"version":1,"settings":{"address":"http://localhost:8080","folders":[null]},"games":[]}""")]
    [InlineData("""{"version":1,"settings":{"address":"http://localhost:8080","folders":[]},"games":[{"title":"A"}]}""")]
    // Written by another version of the app.
    [InlineData("""{"version":2,"settings":{"address":"http://localhost:8080","folders":[]},"games":[]}""")]
    public void A_state_that_cannot_be_read_is_set_aside(string content)
    {
        File.WriteAllText(StatePath, content);

        var state = Open();

        Assert.Empty(state.Games);
        Assert.Equal(ServerAddress.Default, state.Settings.Address);
        Assert.Equal(content, File.ReadAllText(StatePath + ".bad"));
        Assert.Single(_log.Entries);
        state.Merge([Found("Celeste")]);
        state.Save();
        Assert.Equal("Celeste", Assert.Single(Open().Games).Title);
    }

    [Fact]
    public void An_unknown_field_does_not_lose_the_state()
    {
        var state = Open();
        state.Merge([Found("Celeste")]);
        state.Save();
        var text = File.ReadAllText(StatePath);
        File.WriteAllText(StatePath, string.Concat("{\"future\":{\"a\":[1]},", text.AsSpan(text.IndexOf('{') + 1)));

        Assert.Equal("Celeste", Assert.Single(Open().Games).Title);
        Assert.False(File.Exists(StatePath + ".bad"));
    }

    [Theory]
    [InlineData("http://evil.example.com")]
    [InlineData("nothing")]
    public void An_address_that_is_not_allowed_is_not_used(string address)
    {
        File.WriteAllText(StatePath, $$"""{"version":1,"settings":{"language":"pt","address":"{{address}}","folders":[]},"games":[]}""");

        Assert.Equal(ServerAddress.Default, Open().Settings.Address);
    }

    [Fact]
    public void A_failed_save_keeps_the_old_file_and_leaves_nothing_behind()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Unix lets a folder refuse new files with a simple permission.");
            return;
        }

        var state = Open();
        state.Merge([Found("Celeste")]);
        state.Save();
        var before = File.ReadAllBytes(StatePath);
        state.Merge([Found("Hades")]);
        File.SetUnixFileMode(_data.Folder.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.SkipWhen(Environment.UserName == "root", "The permissions do not stop root.");
            Assert.ThrowsAny<UnauthorizedAccessException>(state.Save);
        }
        finally
        {
            File.SetUnixFileMode(_data.Folder.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Assert.Equal(before, File.ReadAllBytes(StatePath));
        Assert.Equal([StatePath], _data.Files);
    }

    [Fact]
    public void A_swap_that_fails_leaves_no_temporary_file()
    {
        var state = Open();
        state.Merge([Found("Celeste")]);
        Directory.CreateDirectory(StatePath);

        var failure = Record.Exception(state.Save);

        Assert.True(failure is IOException or UnauthorizedAccessException, $"{failure}");
        Assert.Empty(_data.Files);
    }

    [Fact]
    public void Half_a_temporary_file_of_a_crash_is_ignored()
    {
        var state = Open();
        state.Merge([Found("Celeste")]);
        state.Save();
        File.WriteAllText(StatePath + ".tmp", "{\"version\":1,");

        Assert.Single(Open().Games);
    }

    [Fact]
    public async Task Many_threads_do_not_lose_games_or_break_the_file()
    {
        var state = Open();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (var index = 0; index < 25; index++)
            {
                state.Merge([Found($"Game {thread} {index}"), Found("Shared")]);
                state.Save();
                Assert.All(state.Games, game => Assert.NotNull(game.Title));
            }
        }, Token)));

        Assert.Equal(201, state.Games.Count);
        Assert.Equal(201, Open().Games.Count);
        Assert.Equal([StatePath], _data.Files);
    }

    [Fact]
    public void The_same_game_by_path_number_or_title_is_there_once()
    {
        var state = Open();
        state.Merge([Found("Pokémon™ Snap", GameStore.Heroic, "/games/snap", confirm: true), Found("Hades", path: "/steam/Hades", steam: 1145360)]);
        var ids = state.Games.Select(game => game.Id).ToList();

        state.Merge(
        [
            Found("Something else", GameStore.Heroic, "/games/snap"),
            Found("POKEMON SNAP", GameStore.Epic, "/epic/snap"),
            Found("Hades (renamed)", GameStore.Heroic, "/heroic/hades", steam: 1145360),
            Found("Tunic"), Found("tunic!", GameStore.Gog, "/gog/tunic"),
        ]);

        Assert.Equal(3, state.Games.Count);
        Assert.Equal(ids, state.Games.Take(2).Select(game => game.Id));
    }

    [Fact]
    public void Titles_made_of_symbols_are_different_games()
    {
        var state = Open();

        state.Merge([Found("!!!", path: "/a"), Found("???", path: "/b")]);

        Assert.Equal(2, state.Games.Count);
    }

    [Fact]
    public void A_game_that_is_not_found_again_stays()
    {
        var state = Open();
        state.Merge([Found("Celeste"), Found("Hades")]);

        state.Merge([Found("Hades")]);
        state.Merge([]);

        Assert.Equal(["Celeste", "Hades"], state.Games.Select(game => game.Title));
    }

    [Fact]
    public void The_hours_are_those_of_the_last_search_with_the_game()
    {
        var state = Open();
        state.Merge([Found("A", minutes: 100), Found("B"), Found("C", minutes: 5), Found("D", minutes: 9)]);

        state.Merge([Found("A", minutes: 40), Found("B", minutes: 7), Found("C")]);

        Assert.Equal([40, 7, null, 9], state.Games.Select(game => game.Minutes));
    }

    [Fact]
    public void In_one_search_the_most_hours_of_the_same_game_stay()
    {
        var state = Open();
        state.Merge([Found("A", path: "/a", steam: 1, minutes: 100)]);

        // The search does not know that these are the same, but the state does.
        state.Merge([Found("A", GameStore.Epic, "/b", minutes: 40), Found("Renamed", path: "/c", steam: 1, minutes: 60), Found("Other", GameStore.Gog, "/c")]);

        Assert.Equal(60, Assert.Single(state.Games).Minutes);
    }

    [Fact]
    public void Games_opened_by_the_same_program_are_different_games()
    {
        FoundGame[] found =
        [
            Found("One", path: "/usr/bin/flatpak", isProgram: true), Found("Two", GameStore.Heroic, "/usr/bin/flatpak", isProgram: true),
            Found("!!!", path: "/usr/bin/flatpak", isProgram: true),
        ];
        var state = Open();
        state.Merge(found);
        state.Save();

        var again = Open();
        again.Merge(found);
        again.Merge([Found("Three", GameStore.Folder, "/usr/bin/flatpak")]);

        Assert.Equal(["One", "Two", "!!!", "Three"], again.Games.Select(game => game.Title));
        Assert.Equal([true, true, true, false], again.Games.Select(game => game.IsProgram));
    }

    [Fact]
    public async Task A_new_search_does_not_undo_what_was_decided()
    {
        var library = new FakeLibrary();
        library.Known("Celeste", 5);
        var state = Open();
        FoundGame[] found = [Found("Celeste", steam: 504230), Found("Folder", GameStore.Heroic, confirm: true), Found("Unwanted", GameStore.Heroic, confirm: true)];
        state.Merge(found);
        var importer = library.Importer(state, _log);
        await importer.RunAsync(Token);
        await importer.ConfirmAsync([new Choice(state.Games[2].Id, ChoiceKind.Skip)], Token);
        var before = state.Games.Select(game => (game.Id, game.Status, game.GameId)).ToList();
        Assert.Equal([LocalGameStatus.InLibrary, LocalGameStatus.ToConfirm, LocalGameStatus.Skipped], before.Select(game => game.Status));

        state.Merge(found);
        // Now also in a store that is sure of it, which must not bring back what was refused.
        state.Merge([Found("Unwanted", GameStore.Steam, "/steam/unwanted", 99)]);

        Assert.Equal(before, state.Games.Select(game => (game.Id, game.Status, game.GameId)));
    }

    [Fact]
    public async Task Forgetting_the_library_sends_again_only_what_was_there()
    {
        var library = new FakeLibrary();
        library.Known("Celeste", 5);
        var state = Open();
        state.Merge([Found("Celeste"), Found("Folder", GameStore.Heroic, confirm: true), Found("Unwanted", GameStore.Heroic, confirm: true)]);
        var importer = library.Importer(state, _log);
        await importer.RunAsync(Token);
        await importer.ConfirmAsync([new Choice(state.Games[2].Id, ChoiceKind.Skip)], Token);

        state.ForgetLibrary();

        Assert.Equal([LocalGameStatus.Waiting, LocalGameStatus.ToConfirm, LocalGameStatus.Skipped], state.Games.Select(game => game.Status));
        Assert.Equal((null, null), (state.Games[0].GameId, state.Games[0].IsNew));
    }
}
