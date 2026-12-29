using System.Text.Json.Nodes;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The same game once, also against what state.json already has.</summary>
public sealed class ShortcutStateTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "gamesphere-made-up");
    private static readonly string Rocket = Path.Combine(Root, "Rocket");
    private static readonly string Program = Path.Combine(Rocket, "bin", "Game.exe");

    public void Dispose() => _data.Dispose();

    private LocalState Open() => new(_data.Folder, _log);

    private static FoundGame Folder(string title = "Rocket", GameStore store = GameStore.Gog, string? path = null, int? steam = null)
        => new(title, store, path ?? Rocket, steam, 10, false);

    private static FoundGame Shortcut(string title = "Game.exe", string? program = null, uint id = 7, int? minutes = 40)
        => new(title, GameStore.Steam, program ?? Program, null, minutes, true, true)
        {
            Shortcut = new SteamShortcut(id, program ?? Program),
        };

    private LocalState With(params FoundGame[] found)
    {
        var state = Open();
        state.Merge(found);
        return state;
    }

    /// <summary>What the person or the site did meanwhile, written where the app keeps it.</summary>
    private LocalState Change(LocalState state, string title, params (string Name, JsonNode? Value)[] values)
    {
        state.Save();
        var path = _data.Folder.FilePath("state.json");
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        var game = saved["games"]!.AsArray().Single(entry => (string?)entry!["title"] == title)!;
        foreach (var (name, value) in values)
        {
            game[name] = value;
        }

        File.WriteAllText(path, saved.ToJsonString());
        return Open();
    }

    private static (string, JsonNode?)[] InLibrary => [("status", "inLibrary"), ("gameId", 3)];

    private static (string, JsonNode?)[] Removed => [("status", "skipped"), ("isRemoved", true), ("gameId", null)];

    [Fact]
    public void A_known_game_only_gains_the_shortcut()
    {
        var state = With(Folder());
        state = Change(state, "Rocket", InLibrary);
        var before = Assert.Single(state.Games);

        state.Merge([Shortcut()]);

        Assert.Equal(before with { Shortcut = new SteamShortcut(7, Program) }, Assert.Single(state.Games));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Both_new_in_one_search_are_one_game(bool isShortcutFirst)
    {
        var state = With(isShortcutFirst ? [Shortcut(), Folder()] : [Folder(), Shortcut()]);

        var game = Assert.Single(state.Games);
        Assert.Equal(("Rocket", Rocket, false, 10), (game.Title, game.Path, game.IsProgram, game.Minutes));
        Assert.Equal(7u, game.Shortcut!.Id);
    }

    [Fact]
    public void A_game_to_validate_keeps_waiting()
    {
        var state = With(Folder(store: GameStore.Folder));

        state.Merge([Shortcut("Rocket")]);

        var game = Assert.Single(state.Games);
        Assert.Equal((LocalGameStatus.ToValidate, Rocket), (game.Status, game.Path));
        Assert.NotNull(game.Shortcut);
    }

    [Fact]
    public void A_removed_game_stays_removed()
    {
        var state = With(Folder());
        state = Change(state, "Rocket", Removed);

        state.Merge([Folder(), Shortcut()]);

        Assert.True(Assert.Single(state.Games).IsRemoved);
    }

    [Fact]
    public void The_entry_of_a_removed_shortcut_stays_and_the_game_gains_the_shortcut()
    {
        var state = With(Shortcut());
        state = Change(state, "Game.exe", Removed);
        state.Merge([Folder()]);

        state.Merge([Folder(), Shortcut()]);

        Assert.Equal(2, state.Games.Count);
        Assert.NotNull(state.Games.Single(game => game.Title == "Rocket").Shortcut);
        Assert.True(state.Games.Single(game => game.Title == "Game.exe").IsRemoved);
    }

    [Theory]
    [InlineData(GameStore.Gog, "Game.exe")]
    [InlineData(GameStore.Gog, "Rocket")]
    [InlineData(GameStore.Folder, "Rocket")]
    public void The_entry_of_a_shortcut_that_was_only_found_leaves(GameStore store, string title)
    {
        var state = With(Shortcut(title));

        state.Merge([Folder(store: store), Shortcut(title)]);

        var game = Assert.Single(state.Games);
        Assert.Equal((store, Rocket, false), (game.Store, game.Path, game.IsProgram));
        Assert.NotNull(game.Shortcut);
    }

    [Theory]
    [InlineData("library")]
    [InlineData("decided")]
    [InlineData("busy")]
    public void The_entry_of_a_shortcut_that_counts_stays_apart(string why)
    {
        var state = With(Shortcut());
        state = Change(state, "Game.exe", why switch
        {
            "library" => InLibrary,
            "decided" => [("isDecided", true)],
            _ => [],
        });

        state.Merge([Folder(), Shortcut()], why == "busy" ? new HashSet<Guid> { state.Games[0].Id } : null);

        Assert.Equal(2, state.Games.Count);
        Assert.Null(state.Games.Single(game => game.Title == "Rocket").Shortcut);
        Assert.NotNull(state.Games.Single(game => game.Title == "Game.exe").Shortcut);
    }

    [Fact]
    public void A_refused_folder_does_not_take_the_shortcut()
    {
        var state = With(Folder(store: GameStore.Folder));
        state = Change(state, "Rocket", ("status", "skipped"));

        state.Merge([Shortcut()]);

        Assert.Equal(2, state.Games.Count);
        Assert.Null(state.Games.Single(game => game.Title == "Rocket").Shortcut);
    }

    [Fact]
    public void With_two_programs_the_one_that_already_is_the_shortcut_stays()
    {
        var other = Path.Combine(Rocket, "Other.exe");
        var state = With(Folder(), Shortcut());

        state.Merge([Folder(), Shortcut("Other", other, 8), Shortcut()]);

        Assert.Equal(Program, state.Games.Single(game => game.Title == "Rocket").Shortcut!.Program);
        Assert.Equal(["Other", "Rocket"], state.Games.Select(game => game.Title).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void With_two_new_programs_neither_is_the_game()
    {
        var state = With(Folder(), Shortcut(), Shortcut("Other", Path.Combine(Rocket, "Other.exe"), 8));

        Assert.Equal(3, state.Games.Count);
        Assert.Null(state.Games.Single(game => game.Title == "Rocket").Shortcut);
    }

    [Theory]
    [InlineData("flatpak")]
    [InlineData("Launcher.exe")]
    public void A_shared_program_or_a_launcher_is_of_no_folder(string name)
        => Assert.Equal(2, With(Folder(), Shortcut("Other", Path.Combine(Rocket, name))).Games.Count);

    [Fact]
    public void A_minecraft_folder_takes_no_shortcut()
        => Assert.Equal(2, With(Folder("Minecraft", GameStore.Minecraft), Shortcut()).Games.Count);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_loose_folder_of_a_shortcut_in_the_library_is_not_added(bool isSameSearch)
    {
        var state = With(Shortcut());
        state = Change(state, "Game.exe", InLibrary);

        state.Merge(isSameSearch
            ? [Folder(store: GameStore.Folder), Shortcut()]
            : [Folder(store: GameStore.Folder)]);

        Assert.Equal("Game.exe", Assert.Single(state.Games).Title);
    }

    [Theory]
    [InlineData(GameStore.Steam, 10)]
    [InlineData(GameStore.Folder, null)]
    public void A_shortcut_with_the_title_of_a_known_game_gives_it_only_the_shortcut(GameStore store, int? steam)
    {
        var elsewhere = Path.Combine(Root, "Elsewhere", "run.exe");
        var state = With(Folder(store: store, steam: steam));
        var before = Assert.Single(state.Games);

        state.Merge([Shortcut("Rocket", elsewhere)]);

        Assert.Equal(before with { Shortcut = new SteamShortcut(7, elsewhere) }, Assert.Single(state.Games));
    }

    [Fact]
    public void The_shortcut_is_remembered_and_an_older_state_opens()
    {
        var state = With(Folder(), Shortcut());
        state.Save();

        Assert.Equal(new SteamShortcut(7, Program), Assert.Single(Open().Games).Shortcut);
        File.WriteAllText(_data.Folder.FilePath("state.json"), """
            {"version":1,"settings":{"address":"http://localhost:8080","folders":[],"hasSearched":true},"games":[
              {"id":"6f0c1b7e-7f53-4c55-9a37-0b0f6c2a4f11","title":"Old","store":"steam","path":"/games/old","steamAppId":null,
               "minutes":5,"needsConfirmation":true,"status":"waiting","isProgram":true,"candidates":[]}]}
            """);
        Assert.Null(Assert.Single(Open().Games).Shortcut);
        Assert.Empty(_log.Entries);
    }

    private static uint[] Ids(LocalState state) => [.. state.Games.Select(game => game.Shortcut?.Id).OfType<uint>().Order()];

    /// <summary>The entry that an earlier version of the app made for a shortcut, which has no <c>Shortcut</c>.</summary>
    private LocalState Old(string title, string program, bool isInLibrary = false)
    {
        var state = With(Shortcut(title, program));
        return Change(state, title, [("shortcut", null), .. isInLibrary ? InLibrary : []]);
    }

    [Fact]
    public void A_shortcut_renamed_in_Steam_keeps_its_entry()
    {
        var state = With(Shortcut("Before"));

        state.Merge([Shortcut("After")]);

        Assert.Equal("Before", Assert.Single(state.Games).Title);
    }

    [Fact]
    public void A_number_that_goes_to_another_program_and_title_leaves_the_old_entry()
    {
        var state = With(Shortcut("Before"));

        state.Merge([Shortcut("After", Path.Combine(Root, "tools", "other.exe"))]);

        Assert.Equal(2, state.Games.Count);
        Assert.Equal("After", Assert.Single(state.Games, game => game.Shortcut is not null).Title);
    }

    [Fact]
    public void A_moved_program_keeps_its_entry_when_the_title_is_the_same()
    {
        var moved = Path.Combine(Root, "tools", "moved.exe");
        var state = With(Shortcut("Mine"));

        state.Merge([Shortcut("Mine", moved)]);

        var game = Assert.Single(state.Games);
        Assert.Equal((moved, moved), (game.Path, game.Shortcut!.Program));
    }

    [Fact]
    public void An_earlier_entry_of_a_renamed_shortcut_is_known_by_its_program()
    {
        var state = Old("Before", Program);

        state.Merge([Shortcut("After")]);

        Assert.NotNull(Assert.Single(state.Games).Shortcut);
    }

    [Theory]
    [InlineData("flatpak")]
    [InlineData("Launcher.exe")]
    public void A_shared_program_alone_says_nothing_of_which_entry_it_is(string name)
    {
        var program = Path.Combine(Root, "bin", name);
        var state = Old("Before", program, isInLibrary: true);

        state.Merge([Shortcut("After", program)]);

        Assert.Equal(2, state.Games.Count);
        Assert.Null(state.Games.Single(game => game.Title == "Before").Shortcut);
    }

    [Fact]
    public void Two_shortcuts_of_one_program_say_nothing_of_which_is_an_earlier_entry()
    {
        var state = Old("Before", Program, isInLibrary: true);

        state.Merge([Shortcut("One", id: 8), Shortcut("Two", id: 9)]);

        Assert.Equal(3, state.Games.Count);
        Assert.Null(state.Games.Single(game => game.Title == "Before").Shortcut);
        Assert.Equal([8u, 9u], Ids(state));
    }

    [Fact]
    public void Another_number_and_title_is_never_known_by_the_program_alone()
    {
        var program = Path.Combine(Root, "bin", "flatpak");
        var state = With(Shortcut("Before", program));
        state = Change(state, "Before", InLibrary);

        state.Merge([Shortcut("After", program, 8)]);

        Assert.Equal([7u, 8u], Ids(state));
    }

    [Fact]
    public void No_shortcut_with_the_title_of_another_is_dropped()
    {
        var other = Path.Combine(Root, "tools", "other.exe");
        var state = With(Shortcut("Mine"), Shortcut("Mine", other, 8));

        Assert.Equal([7u, 8u], Ids(state));
        state.Merge([Shortcut("Mine"), Shortcut("Mine", other, 8)]);
        Assert.Equal([7u, 8u], Ids(state));
        Assert.Equal(2, state.Games.Count);
    }

    [Fact]
    public void A_removed_entry_that_was_confirmed_does_not_stop_the_game_of_the_folder()
    {
        var state = With(Shortcut());
        state = Change(state, "Game.exe", [("isDecided", true), .. Removed]);
        state.Merge([Folder()]);

        state.Merge([Folder(), Shortcut()]);

        Assert.Equal(7u, state.Games.Single(game => game.Title == "Rocket").Shortcut!.Id);
        Assert.True(state.Games.Single(game => game.Title == "Game.exe").IsRemoved);
        Assert.Equal([7u], Ids(state));
    }

    [Fact]
    public void A_removed_entry_does_not_come_back_under_a_new_title()
    {
        var state = With(Shortcut("Before"));
        state = Change(state, "Before", Removed);

        state.Merge([Shortcut("After")]);

        Assert.True(Assert.Single(state.Games).IsRemoved);
    }

    [Fact]
    public void Two_numbers_of_one_program_in_a_folder_are_of_no_game()
    {
        var state = With(Folder(), Shortcut("One"), Shortcut("Two", id: 8));

        Assert.Null(state.Games.Single(game => game.Title == "Rocket").Shortcut);
        Assert.Equal([7u, 8u], Ids(state));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_refused_folder_with_the_same_title_behaves_as_before(bool isInside)
    {
        var program = isInside ? Program : Path.Combine(Root, "tools", "run.exe");
        var state = With(Folder(store: GameStore.Folder));
        state = Change(state, "Rocket", ("status", "skipped"));

        state.Merge([Shortcut("Rocket", program)]);

        // As before shortcuts were known: what nobody said anything of gives way to what Steam knows.
        var game = Assert.Single(state.Games);
        Assert.Equal((program, true, LocalGameStatus.Waiting), (game.Path, game.IsProgram, game.Status));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_stored_path_of_an_earlier_entry_is_followed_through_links(bool isInLibrary)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Making links on Windows needs a permission.");
        var folder = Directory.CreateDirectory(_data.Folder.FilePath("games/Rocket")).FullName;
        var program = Path.Combine(folder, "run.exe");
        File.WriteAllText(program, "MZ");
        var link = _data.Folder.FilePath("link");
        Directory.CreateSymbolicLink(link, folder);
        var state = Old("Before", Path.Combine(link, "run.exe"), isInLibrary);

        state.Merge([Folder(store: GameStore.Folder, path: folder)]);

        // In the library, the loose folder is that game. Out of it, both are there until the shortcut is found.
        Assert.Equal(isInLibrary ? 1 : 2, state.Games.Count);
        state.Merge([Folder(store: GameStore.Folder, path: folder), Shortcut("Before", program)]);
        Assert.Single(state.Games);
    }

    [Fact]
    public void The_disk_is_not_read_while_the_state_is_held()
    {
        LocalState state = null!;
        var isHeld = false;
        state = new LocalState(_data.Folder, _log, path =>
        {
            isHeld |= !Elsewhere(() => _ = state.Games);
            return path;
        });

        state.Merge([Folder()]);
        state.Merge([Shortcut()]);

        Assert.False(isHeld);
    }

    [Fact]
    public void What_changes_while_the_disk_is_read_is_seen()
    {
        LocalState state = null!;
        var hasChanged = false;
        var isDone = false;
        state = new LocalState(_data.Folder, _log, path =>
        {
            if (!hasChanged)
            {
                hasChanged = true;
                isDone = Elsewhere(() => state.Merge([Folder()]));
            }

            return path;
        });

        state.Merge([Shortcut()]);

        Assert.True(isDone);
        Assert.Equal(("Rocket", 7u), (Assert.Single(state.Games).Title, state.Games[0].Shortcut?.Id));
    }

    /// <summary>Runs in another thread. False when it did not end, as when something is held by this one.</summary>
    private static bool Elsewhere(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Two_shortcuts_with_one_title_each_keep_their_own_time()
    {
        var other = Path.Combine(Root, "tools", "other.exe");
        IReadOnlyList<FoundGame> shortcuts = [Shortcut("Mine") with { Minutes = 10 }, Shortcut("Mine", other, 8) with { Minutes = 100 }];
        var found = await new GameFinder([new Fixed(shortcuts)], _log)
            .FindAsync([new SearchPlace(Root, PlaceKind.Home)], null, TestContext.Current.CancellationToken);

        var state = With([.. found.Games]);

        Assert.Equal(
            [(7u, 10), (8u, 100)],
            state.Games.Select(game => (game.Shortcut!.Id, game.Minutes!.Value)).Order());
    }

    private sealed class Fixed(IReadOnlyList<FoundGame> games) : IGameSource
    {
        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => games;
    }

    [Fact]
    public void A_shortcut_without_a_program_is_not_whole()
    {
        File.WriteAllText(_data.Folder.FilePath("state.json"), """
            {"version":1,"settings":{"address":"http://localhost:8080","folders":[],"hasSearched":true},"games":[
              {"id":"6f0c1b7e-7f53-4c55-9a37-0b0f6c2a4f11","title":"Old","store":"steam","path":"/games/old","steamAppId":null,
               "minutes":5,"needsConfirmation":true,"status":"waiting","isProgram":true,"candidates":[],
               "shortcut":{"id":7,"program":null}}]}
            """);

        Assert.Empty(Open().Games);
        Assert.NotEmpty(_log.Entries);
    }
}
