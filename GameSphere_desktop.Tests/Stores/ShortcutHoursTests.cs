using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>The hours of the games added to Steam from outside. Steam is made of files and the site is false.</summary>
[Collection(nameof(TestDesk))]
public sealed class ShortcutHoursTests : IDisposable
{
    private const uint Id = 3_000_000_000;
    private const int Official = 620;
    private const string Rocket = "Rocket";

    private readonly string _root = Path.GetFullPath(Directory.CreateTempSubdirectory("gamesphere-tests-").FullName);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string At(string relativePath) => Path.Combine([_root, .. relativePath.Split('/')]);

    private string Write(string relativePath, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(relativePath))!);
        File.WriteAllBytes(At(relativePath), bytes);
        return At(relativePath);
    }

    private string Write(string relativePath, string text) => Write(relativePath, System.Text.Encoding.UTF8.GetBytes(text));

    private string Program => At("games/Rocket/run.exe");

    private void Account(int account, params (long Key, int Minutes)[] times)
    {
        var config = $"home/.local/share/Steam/userdata/{account}/config/";
        Directory.CreateDirectory(At("home/.local/share/Steam/steamapps"));
        Write(config + "shortcuts.vdf", SteamFiles.ShortcutsWithIds((unchecked((int)Id), Rocket, Program)));
        Write(config + "localconfig.vdf", SteamFiles.AppTimes(times));
    }

    private FoundGame Game() => new(Rocket, GameStore.Steam, Program, null, null, false, true)
    {
        Shortcut = new SteamShortcut(Id, Program),
    };

    private Task<TestDesk> DeskAsync(params FoundGame[] others) => DeskAsync(mismatch: false, others);

    private async Task<TestDesk> DeskAsync(bool mismatch, params FoundGame[] others)
    {
        Write("games/Rocket/run.exe", "MZ");
        var desk = new TestDesk().With([Game(), .. others]);
        if (mismatch)
        {
            desk.Server.Hours.Before = what => what.Contains("steam-official", StringComparison.Ordinal)
                ? Task.FromException(new ApiException(ApiFailure.Rejected, "steam_app_mismatch"))
                : Task.CompletedTask;
        }

        desk.Places.Connected = [new SearchPlace(At("home"), PlaceKind.Home)];
        await desk.ImportAsync();
        // The reading after the search waits for 10 minutes after the one of the start.
        await NextAsync(desk);
        return desk;
    }

    private static Task IdleAsync(TestDesk desk) => TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending);

    private static async Task NextAsync(TestDesk desk)
    {
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
    }

    private static int Game(TestDesk desk) => desk.Kept(Rocket).GameId!.Value;

    private static IEnumerable<string> SteamSends(TestDesk desk)
        => desk.Server.Hours.Sends.Where(send => send.Contains("steam-", StringComparison.Ordinal));

    [AvaloniaFact]
    public async Task Each_total_goes_by_itself_and_again_only_when_it_changes()
    {
        Account(1, (unchecked((int)Id), 70), (Official, 200));
        Write("games/Rocket/steam_appid.txt", "620");
        using var desk = await DeskAsync();

        string[] sent = [$"put {Game(desk)} steam-shortcut 70", $"put {Game(desk)} steam-official 200 of 620"];
        Assert.Equal(sent, SteamSends(desk));
        await NextAsync(desk);
        Assert.Equal(sent, SteamSends(desk));

        Account(1, (Id, 90), (Official, 200));
        await NextAsync(desk);

        Assert.Equal([.. sent, $"put {Game(desk)} steam-shortcut 90"], SteamSends(desk));
    }

    [AvaloniaTheory]
    [InlineData("480")]
    [InlineData("broken")]
    [InlineData("621")]
    public async Task Without_a_number_that_can_be_trusted_only_the_time_of_the_shortcut_goes(string number)
    {
        Account(1, (Id, 70), (Official, 200), (480, 300), (621, 400));
        Write("games/Rocket/steam_appid.txt", number);
        var other = new FoundGame("Other", GameStore.Steam, At("games/Other"), 621, null, false);
        using var desk = await DeskAsync(other);

        Assert.Equal([$"put {Game(desk)} steam-shortcut 70"], SteamSends(desk));
        Assert.Null(desk.Kept(Rocket).SteamAppId);
    }

    [AvaloniaFact]
    public async Task The_time_of_another_account_is_never_used()
    {
        Account(1, (Id, 70));
        var other = "home/.local/share/Steam/userdata/2/config/";
        Write(other + "shortcuts.vdf", SteamFiles.ShortcutsWithIds((5, "Theirs", Program)));
        Write(other + "localconfig.vdf", SteamFiles.AppTimes((Id, 900), (Official, 900)));
        Write("home/.local/share/Steam/config/loginusers.vdf", SteamFiles.LoginUsers((2, true)));
        using var desk = await DeskAsync();

        Assert.Empty(SteamSends(desk));
    }

    [AvaloniaFact]
    public async Task A_number_of_another_game_is_not_asked_again_and_is_not_a_failure()
    {
        Account(1, (Official, 200));
        Write("games/Rocket/steam_appid.txt", "620");
        using var desk = await DeskAsync(mismatch: true);
        var sends = SteamSends(desk).Count();
        await NextAsync(desk);
        Assert.Equal(sends, SteamSends(desk).Count());

        Account(1, (Official, 201));
        await NextAsync(desk);

        Assert.Equal(sends + 1, SteamSends(desk).Count());
        Assert.False(desk.Session.Stores.HasFailed);
    }

    [AvaloniaFact]
    public async Task With_the_catalogue_down_the_other_official_totals_wait()
    {
        var portal = At("games/Portal/run.exe");
        var config = "home/.local/share/Steam/userdata/1/config/";
        Directory.CreateDirectory(At("home/.local/share/Steam/steamapps"));
        Write(config + "shortcuts.vdf", SteamFiles.ShortcutsWithIds((unchecked((int)Id), Rocket, Program), (5, "Portal", portal)));
        Write(config + "localconfig.vdf", SteamFiles.AppTimes((Id, 70), (5, 80), (620, 200), (621, 300)));
        Write("games/Rocket/steam_appid.txt", "620");
        Write("games/Portal/steam_appid.txt", "621");
        Write("games/Rocket/run.exe", "MZ");
        Write("games/Portal/run.exe", "MZ");
        using var desk = new TestDesk().With(Game(), new FoundGame("Portal", GameStore.Steam, portal, null, null, false, true)
        {
            Shortcut = new SteamShortcut(5, portal),
        });
        desk.Places.Connected = [new SearchPlace(At("home"), PlaceKind.Home)];
        desk.Server.Hours.Before = what => what.Contains("steam-official", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(ApiFailure.Server, "catalog_unavailable"))
            : Task.CompletedTask;
        await desk.ImportAsync();

        await NextAsync(desk);

        Assert.Single(SteamSends(desk), send => send.Contains("steam-official", StringComparison.Ordinal));
        Assert.Equal(2, SteamSends(desk).Count(send => send.Contains("steam-shortcut", StringComparison.Ordinal)));
        Assert.True(desk.Session.Stores.HasFailed);
    }

    [AvaloniaTheory]
    [InlineData("Game.exe", 2)]
    [InlineData("Rocket", 1)]
    public async Task The_search_shows_a_shortcut_of_a_refused_folder_as_it_will_be_kept(string title, int shown)
    {
        var folder = At("games/Rocket");
        var program = Write("games/Rocket/Game.exe", "MZ");
        var loose = new FoundGame("Rocket", GameStore.Folder, folder, null, null, true);
        using var desk = new TestDesk();
        desk.Finder.Games.Add(loose);
        await desk.ImportAsync();
        await desk.Session.RejectAsync([desk.Kept("Rocket").Id]);
        var places = new[] { new SearchPlace(At("home"), PlaceKind.Home) };
        Directory.CreateDirectory(At("home"));
        var merged = await new GameFinder(
            [new Fixed([loose, new FoundGame(title, GameStore.Steam, program, null, 5, true, true)
            {
                Shortcut = new SteamShortcut(Id, program),
            }])], new MemoryLog()).FindAsync(places, null, TestContext.Current.CancellationToken);
        Assert.Single(merged.Games);
        desk.Finder.Games.Clear();
        desk.Finder.Games.AddRange(merged.Games);

        await desk.Session.SearchAsync();
        await IdleAsync(desk);

        Assert.Equal(shown, desk.Session.Found.Count);
        Assert.Equal(shown == 2, desk.Session.Found.Single(game => game.Path == folder).Shortcut is null);
    }

    private sealed class Fixed(IReadOnlyList<FoundGame> games) : IGameSource
    {
        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => games;
    }

    [AvaloniaFact]
    public async Task A_broken_file_of_steam_does_not_stop_epic()
    {
        Account(1, (Id, 70));
        Write("home/.local/share/Steam/userdata/1/config/shortcuts.vdf", new byte[] { 0, 1, 2 });
        using var desk = new TestDesk().With(
            Game(), new FoundGame("Sugar Rush", GameStore.Heroic, At("games/Sugar"), null, null, false)
            {
                Heroic = new HeroicGame(HeroicRunner.Legendary, "Sugar"),
            });
        desk.Places.Connected = [new SearchPlace(At("home"), PlaceKind.Home)];
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 100));
        desk.Heroic.Version("2.22.4");
        desk.EpicAnswer = () => FakeHandler.Json("""[{"artifactId":"Sugar","totalTime":36000}]""");
        await desk.ImportAsync();
        await NextAsync(desk);

        Assert.Equal(EpicLinkResult.Linked, await desk.Session.Stores.LinkEpicAsync());
        await IdleAsync(desk);

        Assert.Equal(700, desk.Server.Hours.Hours[(desk.Kept("Sugar Rush").GameId!.Value, "epic")]);
        Assert.Equal(EpicFailure.None, desk.Session.Stores.State.EpicFailure);
        Assert.Empty(SteamSends(desk));
        Assert.NotEmpty(desk.Log.Entries);
        Assert.Null(desk.Session.Problem);
    }
}
