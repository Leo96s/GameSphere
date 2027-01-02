using System.Collections;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>Whole flows of the games added to Steam from outside: search, state, hours, and search again.</summary>
[Collection(nameof(TestDesk))]
public sealed class ShortcutIndependentTests : IDisposable
{
    private const uint Id = 3_000_000_000;

    private readonly string _root = Path.GetFullPath(Directory.CreateTempSubdirectory("gamesphere-tests-").FullName);
    private readonly MemoryLog _log = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string At(string relativePath) => Path.Combine([_root, .. relativePath.Split('/')]);

    private string Write(string relativePath, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(relativePath))!);
        File.WriteAllBytes(At(relativePath), bytes);
        return At(relativePath);
    }

    private string Write(string relativePath, string text) => Write(relativePath, System.Text.Encoding.UTF8.GetBytes(text));

    private SearchPlace Home(string name = "home") => new(At(name), PlaceKind.Home);

    private void Account(string home, string title, string program, params (long Key, int Minutes)[] times)
    {
        var config = $"{home}/.local/share/Steam/userdata/1/config/";
        Directory.CreateDirectory(At($"{home}/.local/share/Steam/steamapps"));
        Write(config + "shortcuts.vdf", SteamFiles.ShortcutsWithIds((unchecked((int)Id), title, program)));
        Write(config + "localconfig.vdf", SteamFiles.AppTimes(times));
    }

    private FoundGame Folder(string title, string folder)
    {
        Directory.CreateDirectory(At(folder));
        return new(title, GameStore.Gog, At(folder), null, 10, false);
    }

    private async Task<IReadOnlyList<FoundGame>> FindAsync(
        IReadOnlyList<SearchPlace> places, IReadOnlyList<FoundGame> others, bool isSteamFirst = true)
    {
        IGameSource steam = new SteamSource(_log);
        IGameSource fixedGames = new FixedSource(others);
        var finder = new GameFinder(isSteamFirst ? [steam, fixedGames] : [fixedGames, steam], _log);
        return (await finder.FindAsync(places, null, Token)).Games;
    }

    private static void Put(TestDesk desk, IReadOnlyList<FoundGame> found)
    {
        desk.Finder.Games.Clear();
        desk.With([.. found]);
    }

    private static Task IdleAsync(TestDesk desk) => TestDesk.Until(
        () => desk.Session.Work == SessionWork.None && !desk.Session.Stores.IsReading && !desk.Session.IsSending);

    private static async Task ReadAsync(TestDesk desk)
    {
        await IdleAsync(desk);
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
    }

    private async Task<TestDesk> ImportAsync(IReadOnlyList<SearchPlace> places, IReadOnlyList<FoundGame> others)
    {
        var desk = new TestDesk();
        desk.Places.Connected = places;
        Put(desk, await FindAsync(places, others));
        await desk.ImportAsync();
        await ReadAsync(desk);
        return desk;
    }

    private async Task SearchAgainAsync(TestDesk desk, IReadOnlyList<FoundGame> others, bool isSteamFirst = true)
    {
        Put(desk, await FindAsync(desk.Places.Connected, others, isSteamFirst));
        await desk.Session.SearchAsync();
        await ReadAsync(desk);
    }

    private static string[] SteamSends(TestDesk desk)
        => [.. desk.Server.Hours.Sends.Where(send => send.Contains("steam-", StringComparison.Ordinal))];

    private static string Kept(TestDesk desk) => JsonSerializer.Serialize(desk.State.Games, TestJson.Plain);

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_second_search_of_the_same_things_changes_and_sends_nothing(bool isSteamFirst)
    {
        var program = Write("games/Rocket/a/b/c/Game.exe", "MZ");
        Write("games/Rocket/steam_appid.txt", "620");
        Account("home", "Game.exe", program, (Id, 70), (620, 200));
        FoundGame[] others = [Folder("Rocket", "games/Rocket")];
        using var desk = await ImportAsync([Home()], others);

        var game = Assert.Single(desk.State.Games);
        Assert.Equal(("Rocket", At("games/Rocket"), LocalGameStatus.InLibrary), (game.Title, game.Path, game.Status));
        Assert.Equal(new SteamShortcut(Id, program), game.Shortcut);
        Assert.Equal(
            [$"put {game.GameId} steam-shortcut 70", $"put {game.GameId} steam-official 200 of 620"], SteamSends(desk));
        var (before, sent) = (Kept(desk), desk.Server.Hours.Sends.Count);

        await SearchAgainAsync(desk, others, isSteamFirst);
        await SearchAgainAsync(desk, others, !isSteamFirst);

        Assert.Equal(before, Kept(desk));
        Assert.Equal(sent, desk.Server.Hours.Sends.Count);
    }

    [AvaloniaFact]
    public async Task A_game_moved_to_another_folder_keeps_one_entry_and_its_shortcut()
    {
        Account("home", "Game.exe", Write("games/Rocket/Game.exe", "MZ"), (Id, 70));
        using var desk = await ImportAsync([Home()], [Folder("Rocket", "games/Rocket")]);
        var id = Assert.Single(desk.State.Games).GameId;

        Directory.CreateDirectory(At("other"));
        Directory.Move(At("games/Rocket"), At("other/Rocket"));
        Account("home", "Game.exe", At("other/Rocket/Game.exe"), (Id, 90));
        await SearchAgainAsync(desk, [Folder("Rocket", "other/Rocket")]);

        var game = Assert.Single(desk.State.Games);
        Assert.Equal((id, At("other/Rocket"), At("other/Rocket/Game.exe")), (game.GameId, game.Path, game.Shortcut!.Program));
        Assert.Equal([$"put {id} steam-shortcut 70", $"put {id} steam-shortcut 90"], SteamSends(desk));
    }

    [AvaloniaFact]
    public async Task A_shortcut_renamed_in_Steam_never_gives_its_hours_to_a_second_game()
    {
        var program = Write("tools/run.exe", "MZ");
        Account("home", "Rocket", program, (Id, 70));
        FoundGame[] others = [Folder("Rocket", "games/Rocket"), Folder("Portal", "games/Portal")];
        using var desk = await ImportAsync([Home()], others);
        Assert.Equal(new SteamShortcut(Id, program), desk.Kept("Rocket").Shortcut);

        Account("home", "Portal", program, (Id, 90));
        await SearchAgainAsync(desk, others);

        Assert.Single(SteamSends(desk), send => send.EndsWith(" steam-shortcut 90", StringComparison.Ordinal));
        Assert.Single(desk.State.Games, game => game.Shortcut?.Id == Id);
    }

    [AvaloniaFact]
    public async Task A_shortcut_pointed_at_another_game_never_gives_its_hours_to_both()
    {
        var first = Write("games/Rocket/run.exe", "MZ");
        var second = Write("games/Portal/run.exe", "MZ");
        Account("home", "Mine", first, (Id, 70));
        FoundGame[] others = [Folder("Rocket", "games/Rocket"), Folder("Portal", "games/Portal")];
        using var desk = await ImportAsync([Home()], others);
        Assert.Equal(first, desk.Kept("Rocket").Shortcut!.Program);

        Account("home", "Mine", second, (Id, 90));
        await SearchAgainAsync(desk, others);

        Assert.Single(SteamSends(desk), send => send.EndsWith(" steam-shortcut 90", StringComparison.Ordinal));
        Assert.Single(desk.State.Games, game => game.Shortcut?.Id == Id);
    }

    [Theory]
    [InlineData(100, 10)]
    [InlineData(10, 100)]
    public async Task The_same_shortcut_in_two_installs_is_one_game_with_the_most_time(int first, int second)
    {
        var program = Write("tools/run.exe", "MZ");
        Account("home", "Mine", program, (Id, first));
        Account("second", "Mine", program, (Id, second));
        using var data = new TemporaryData();
        var state = new LocalState(data.Folder, _log);
        var found = await FindAsync([Home(), Home("second")], []);
        Assert.Equal(100, Assert.Single(found).Minutes);

        state.Merge(found);
        Assert.Equal(100, Assert.Single(state.Games).Minutes);
        state.Merge(await FindAsync([Home(), Home("second")], []));

        Assert.Equal(100, Assert.Single(state.Games).Minutes);
    }

    [AvaloniaFact]
    public async Task The_files_of_Steam_are_not_read_in_the_thread_of_the_window()
    {
        var program = Write("games/Rocket/Game.exe", "MZ");
        Account("home", "Game.exe", program, (Id, 70));
        var places = new Watched([Home()]);

        using var desk = await ImportAsync(places, [Folder("Rocket", "games/Rocket")]);

        Assert.Single(SteamSends(desk));
        Assert.NotEmpty(places.ReadForHours);
        Assert.All(places.ReadForHours, isWindowThread => Assert.False(isWindowThread));
    }

    [AvaloniaFact]
    public async Task With_the_catalogue_down_the_time_of_the_shortcut_goes_and_the_official_one_later()
    {
        var program = Write("games/Rocket/Game.exe", "MZ");
        Write("games/Rocket/steam_appid.txt", "620");
        Account("home", "Game.exe", program, (Id, 70), (620, 200), (621, 200));
        var places = new[] { Home() };
        using var desk = new TestDesk();
        desk.Places.Connected = places;
        var isDown = true;
        desk.Server.Hours.Before = what => isDown && what.Contains("steam-official", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(ApiFailure.Server, "catalog_unavailable"))
            : Task.CompletedTask;
        Put(desk, await FindAsync(places, [Folder("Rocket", "games/Rocket")]));
        await desk.ImportAsync();
        await ReadAsync(desk);
        var id = desk.Kept("Rocket").GameId!.Value;
        Assert.Equal(70, desk.Server.Hours.Hours[(id, "steam-shortcut")]);
        Assert.False(desk.Server.Hours.Hours.ContainsKey((id, "steam-official")));
        Assert.True(desk.Session.Stores.HasFailed);

        isDown = false;
        await ReadAsync(desk);
        Assert.Equal(200, desk.Server.Hours.Hours[(id, "steam-official")]);

        // Another number with the same minutes is another total.
        Write("games/Rocket/steam_appid.txt", "621");
        await ReadAsync(desk);
        Assert.Equal($"put {id} steam-official 200 of 621", SteamSends(desk)[^1]);
        Assert.Null(desk.Kept("Rocket").SteamAppId);
        Assert.DoesNotContain("621", File.ReadAllText(desk.Data.Folder.FilePath("state.json")).Replace(_root, "", StringComparison.Ordinal)
            .Split("\"stores\"")[0], StringComparison.Ordinal);
    }

    /// <summary>Random folders and shortcuts, some twice as with two installs: what one search says, a second one repeats.</summary>
    [Fact]
    public async Task In_random_worlds_a_second_search_changes_nothing_and_no_shortcut_is_of_two_games()
    {
        var root = At("world");
        string[] folders = [Path.Combine(root, "Rocket"), Path.Combine(root, "Portal"), Path.Combine(root, "Rocket", "Inner")];
        string[] titles = ["Rocket", "Portal", "Inner", "Other", "Mine"];
        string[] programs =
        [
            Path.Combine(folders[0], "a.exe"), Path.Combine(folders[0], "b.exe"), Path.Combine(folders[1], "a.exe"),
            Path.Combine(folders[2], "a.exe"), Path.Combine(root, "tools", "a.exe"), Path.Combine(root, "tools", "b.exe"),
            Path.Combine(folders[0], "Launcher.exe"),
        ];
        var failures = new List<string>();
        for (var seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            var games = new List<FoundGame>();
            foreach (var index in Enumerable.Range(0, folders.Length).Where(_ => random.Next(2) == 0))
            {
                var store = random.Next(3) == 0 ? GameStore.Folder : GameStore.Gog;
                games.Add(new FoundGame(titles[index], store, folders[index], null, 10, false));
            }

            foreach (var index in Enumerable.Range(0, programs.Length).Where(_ => random.Next(3) == 0))
            {
                var title = titles[random.Next(titles.Length)];
                for (var install = random.Next(1, 3); install > 0; install--)
                {
                    games.Add(new FoundGame(title, GameStore.Steam, programs[index], null, random.Next(100), true, true)
                    {
                        Shortcut = new SteamShortcut((uint)index + 1, programs[index]),
                    });
                }
            }

            var shuffled = games.OrderBy(_ => random.Next()).ToArray();
            var found = (await new GameFinder([new FixedSource(shuffled)], _log).FindAsync([Home()], null, Token)).Games;
            using var data = new TemporaryData();
            var state = new LocalState(data.Folder, _log);
            state.Merge(found);
            var first = JsonSerializer.Serialize(state.Games, TestJson.Plain);
            if (state.Games.Where(game => game.Shortcut is not null).GroupBy(game => game.Shortcut!.Program).Any(group => group.Count() > 1))
            {
                failures.Add($"{seed}: one shortcut in two games");
            }

            state.Merge(found);
            if (first != JsonSerializer.Serialize(state.Games, TestJson.Plain))
            {
                failures.Add($"{seed}: the second search changed the state");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} failures: {string.Join("; ", failures.Take(12))}");
    }

    private sealed class FixedSource(IReadOnlyList<FoundGame> games) : IGameSource
    {
        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => games;
    }

    /// <summary>Notes in which thread the places are gone through for the reading of the hours.</summary>
    private sealed class Watched(SearchPlace[] places) : IReadOnlyList<SearchPlace>
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<bool> _read = new();

        public IReadOnlyList<bool> ReadForHours => [.. _read];

        public int Count => places.Length;

        public SearchPlace this[int index] => places[index];

        public IEnumerator<SearchPlace> GetEnumerator()
        {
            if (Environment.StackTrace.Contains("SteamShortcutHours", StringComparison.Ordinal))
            {
                _read.Enqueue(Dispatcher.UIThread.CheckAccess());
            }

            return ((IEnumerable<SearchPlace>)places).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
