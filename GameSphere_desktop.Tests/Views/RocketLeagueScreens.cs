using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.RocketLeague;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>A linked app with Rocket League in a temporary folder, and the screens of its connection.</summary>
internal static class RocketLeagueScreens
{
    public const string Ini = "[TAGame.MatchStatsExporter_TA]\nPacketSendRate=0\nPort=1\n";
    private static readonly DateTimeOffset Then = new(2026, 12, 22, 21, 40, 0, TimeSpan.Zero);

    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["rocket league, off"] = () => PageOfPcAsync(off: true);
        all["rocket league, on"] = () => PageOfPcAsync();
        all["rocket league, broken"] = BrokenAsync;
        all["rocket league, next time"] = () => PageOfPcAsync(then: (desk, folder) =>
        {
            File.WriteAllText(IniOf(folder), Ini);
            LookTwice(desk, desk.State.Games.Single().Id);
        });
        all["rocket league, before turning on"] = () => PageOfPcAsync(off: true, then: (desk, _) =>
            desk.Main.Library.Rocket.TurnOnCommand.Execute(null));
        all["rocket league, numbers"] = () => SheetAsync();
        all["rocket league, numbers, invalid"] = () => SheetAsync(async desk =>
        {
            desk.Main.Library.Rocket.Fields[1].Text = "many";
            await desk.Main.Library.Rocket.SaveCommand.RunAsync();
        });
        all["rocket league, numbers, loading"] = LoadingAsync;
        all["rocket league, numbers, saving"] = () => SheetAsync(desk =>
        {
            desk.Server.Changes.Before = _ => new TaskCompletionSource().Task;
            desk.Main.Library.Rocket.SaveCommand.Execute(null);
            return TestDesk.Until(() => !desk.Main.Library.Rocket.IsIdle);
        });
        all["rocket league, who are you"] = () => WhoAsync();
        all["rocket league, who are you, picked"] = () => WhoAsync(desk => desk.Main.Library.Rocket.Players[0].IsPicked = true);
    }

    /// <summary>A file too large to be read, so the line cannot be put back.</summary>
    private static async Task<TestDesk> BrokenAsync()
    {
        var desk = await PageOfPcAsync(then: (desk, folder) =>
        {
            File.WriteAllText(IniOf(folder), Ini + new string('\n', 70_000));
            LookTwice(desk);
        });
        await TestDesk.Until(() => desk.Session.RocketLeague.State == RocketLeagueState.Broken);
        return desk;
    }

    private static void LookTwice(TestDesk desk, params Guid[] open)
    {
        desk.Session.RocketLeague.Look(open.ToHashSet());
        desk.Session.RocketLeague.Look(open.ToHashSet());
    }

    /// <summary>The page of the game while its totals are still being read.</summary>
    private static async Task<TestDesk> LoadingAsync()
    {
        var (desk, _) = await OpenAsync();
        desk.Server.Site.Before = _ => new TaskCompletionSource().Task;
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single());
        library.Sheet.Tab = GameTab.Achievements;
        return desk;
    }

    private static async Task<TestDesk> WhoAsync(Action<TestDesk>? then = null)
    {
        var (desk, folder) = await OpenAsync();
        await desk.Session.RocketLeague.EnableAsync();
        using var game = new FakeRocketGame(IniOf(folder));
        await game.OpenAsync(desk);
        // The longest name that is kept, to see that it is not cut.
        await game.PlayAsync("M1", ("Ana", "Steam|7|0", 0, 2, 1), ("Um nome de jogador muito comprido que ocupa a linha toda 1234567", "Epic|9|0", 1, 14, 3));
        await TestDesk.Until(() => desk.Main.Library.Rocket.IsAsking);
        then?.Invoke(desk);
        return desk;
    }

    public static string IniOf(string folder) => Path.Combine(folder, "TAGame", "Config", "DefaultStatsAPI.ini");

    /// <summary>The app with Rocket League in the library.</summary>
    public static async Task<(TestDesk Desk, string Folder)> OpenAsync()
    {
        var desk = new TestDesk(texts: Texts.Shared);
        var folder = Path.Combine(desk.Data.Folder.Path, "rocket");
        Directory.CreateDirectory(Path.GetDirectoryName(IniOf(folder))!);
        File.WriteAllText(IniOf(folder), Ini);
        desk.With(new FoundGame("Rocket League", GameStore.Steam, folder, 252950, 90, false));
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await TestDesk.Until(() => desk.Session.Library is { Library: not null, IsReading: false });
        var games = desk.Server.Site.Games;
        var index = games.FindIndex(game => game.Id == desk.State.Games.Single().GameId);
        games[index] = games[index] with { CatalogId = 11198, RocketLeague = Numbers() };
        await desk.Session.Library.RefreshAsync();
        return (desk, folder);
    }

    private static SiteRocketLeague Numbers()
    {
        SiteRocketTotal Total(int? written, int matches) => new(written, matches, (written ?? 0) + matches, written is null ? null : Then);
        return new SiteRocketLeague(
            new SiteRocketTotals(
                Total(640, 6), Total(1810, 21), Total(null, 3), Total(1220, 17), Total(null, 38), Total(905, 9), Total(null, 12),
                Total(null, 1), Total(null, 2), Total(null, 4)),
            6, Then, new SiteRocketMatch(Then, true, true, 2, 4, 1, 3, 0, 500, false));
    }

    private static async Task<TestDesk> PageOfPcAsync(bool off = false, Action<TestDesk, string>? then = null)
    {
        var (desk, folder) = await OpenAsync();
        if (!off)
        {
            await desk.Session.RocketLeague.EnableAsync();
        }

        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single());
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        library.GearCommand.Execute(null);
        then?.Invoke(desk, folder);
        return desk;
    }

    private static async Task<TestDesk> SheetAsync(Func<TestDesk, Task>? then = null)
    {
        var (desk, _) = await OpenAsync();
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single());
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        library.Sheet.Tab = GameTab.Achievements;
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }
}
