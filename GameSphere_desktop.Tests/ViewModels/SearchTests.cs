using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criteria 101, 102, 104 and 105, in the first import and in the library.</summary>
[Collection(nameof(TestDesk))]
public sealed class SearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [AvaloniaFact]
    public async Task The_search_shows_what_happens_in_each_disk()
    {
        using var desk = new TestDesk(isLinked: false);
        desk.Finder.Hold();
        desk.With(TestDesk.Game("Hades"), TestDesk.Game("Celeste", store: GameStore.Epic));
        await desk.Main.StartAsync();
        await desk.Link.LinkCommand.RunAsync();
        desk.Link.FindGamesCommand.Execute(null);
        var import = desk.Main.FirstImport;
        Assert.Same(import, desk.Main.Screen);
        await TestDesk.Until(() => desk.Finder.Calls.Count == 1);
        Assert.Equal([TestDesk.Home, TestDesk.Disk], desk.Finder.Calls[0]);
        Assert.Equal("À procura dos teus jogos", import.Title);
        Assert.All(import.Places, place => Assert.Equal("A seguir", place.StatusText));

        desk.Finder.Progress!.Report(new SearchProgress(TestDesk.Home, true, desk.Finder.Games, desk.Finder.Games));
        desk.Finder.Progress.Report(new SearchProgress(TestDesk.Disk, false, [TestDesk.Game("Hades")], desk.Finder.Games));

        Assert.Equal(["2 jogos", "A procurar"], import.Places.Select(place => place.StatusText));
        Assert.Equal("Steam, Epic", import.Places[0].Stores);
        // The same game in two disks counts once.
        Assert.StartsWith("2 jogos até agora", import.Body);
        Assert.Equal(["Hades", "Celeste"], import.Cards.Select(card => card.Title));

        desk.Finder.Finish();
        await TestDesk.Until(() => import.Step == ImportStep.Result);
        Assert.Equal("2 jogos novos na biblioteca", import.Title);
        Assert.Equal(
            "Nenhum save foi enviado nesta procura. Depois de jogares com a app aberta, enviamos o save quando é claro qual é, ou perguntamos.",
            import.Body);
        Assert.True(import.IsDone);
    }

    [AvaloniaFact]
    public async Task Stopping_opens_the_app_and_sends_nothing()
    {
        using var desk = new TestDesk(isLinked: false).With(TestDesk.Game("Hades"));
        desk.Finder.Hold();
        await desk.Main.StartAsync();
        await desk.Link.LinkCommand.RunAsync();
        desk.Link.FindGamesCommand.Execute(null);
        await TestDesk.Until(() => desk.Finder.Calls.Count == 1);

        desk.Main.FirstImport.StopCommand.Execute(null);
        await TestDesk.Until(() => desk.Session.Work == SessionWork.None);

        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal("Procura parada. Recomeça em Definições.", desk.Main.Announcer.Text);
        Assert.Empty(desk.Library.Handler.Requests);
        desk.Finder.Finish();
        await desk.Main.Preferences.SearchCommand.RunAsync();
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Hades").Status);
    }

    [AvaloniaFact]
    public async Task Nothing_found_says_where_it_looked_and_offers_a_folder()
    {
        using var desk = await new TestDesk().ImportAsync();
        var import = desk.Main.FirstImport;

        Assert.Equal(ImportStep.Empty, import.Step);
        Assert.Equal("Não encontrámos jogos", import.Title);
        Assert.Contains("em 2 sítios", import.Body);
        Assert.Contains("Heroic", import.Body);

        desk.With(TestDesk.Game("Hades"));
        desk.Desktop.Folder = "/pc/disk/mine";
        await import.ChooseFolderCommand.RunAsync();

        Assert.Equal([TestDesk.Home, TestDesk.Disk, new SearchPlace("/pc/disk/mine", PlaceKind.Folder)], desk.Finder.Calls[^1]);
        Assert.Equal(ImportStep.Result, import.Step);
        Assert.Equal(["/pc/disk/mine"], new LocalState(desk.Data.Folder, desk.Log).Settings.Folders);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_games_are_kept_and_sent_when_it_is_back()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"), TestDesk.Game("Celeste"));
        desk.Library.Before = _ => TestDesk.Offline();
        await desk.ImportAsync();
        var import = desk.Main.FirstImport;

        Assert.Equal(ImportStep.NotSent, import.Step);
        Assert.Equal("Falta enviar 2 jogos", import.Title);
        Assert.Contains("segue sozinha quando a ligação voltar", import.Body);
        Assert.Equal(2, new LocalState(desk.Data.Folder, desk.Log).Games.Count(game => game.Status == LocalGameStatus.Waiting));

        desk.Library.Before = null;
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        await TestDesk.Until(() => desk.State.Games.All(game => game.Status == LocalGameStatus.InLibrary) && !desk.Session.IsSending);
        Assert.Equal(ImportStep.Result, import.Step);
        Assert.Equal("2 jogos novos na biblioteca", import.Title);
    }

    [AvaloniaFact]
    public async Task It_tries_again_alone_from_1_to_15_minutes_apart()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Library.Before = _ => TestDesk.Offline();
        await desk.ImportAsync();

        foreach (var minutes in new[] { 1, 2, 4, 8, 15, 15 })
        {
            var wait = TimeSpan.FromMinutes(minutes);
            await TestDesk.Until(() => desk.Clock.Waits[^1] == wait || desk.Clock.Waits.Contains(wait));
            var before = desk.Library.Handler.Requests.Count;
            desk.Clock.Advance(wait - TimeSpan.FromSeconds(1));
            Assert.False(desk.Session.IsSending);
            Assert.Equal(before, desk.Library.Handler.Requests.Count);
            var waits = desk.Clock.Waits.Count(asked => asked >= TimeSpan.FromMinutes(1));
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            await TestDesk.Until(() => desk.Clock.Waits.Count(asked => asked >= TimeSpan.FromMinutes(1)) == waits + 1 && !desk.Session.IsSending);
            Assert.True(desk.Library.Handler.Requests.Count > before);
        }

        Assert.Equal(
            [1, 2, 4, 8, 15, 15, 15],
            desk.Clock.Waits.Where(asked => asked >= TimeSpan.FromMinutes(1)).Select(asked => asked.TotalMinutes));
    }

    [AvaloniaTheory]
    [InlineData(429, "O site pediu para esperar")]
    [InlineData(503, "O site falhou a meio")]
    public async Task A_site_that_fails_says_why_and_can_be_tried_now(int status, string reason)
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Library.Before = _ => FakeHandler.Error(status);
        await desk.ImportAsync();

        Assert.Contains(reason, desk.Main.FirstImport.Body);
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        Assert.True(desk.Main.Library.HasFailure);
        Assert.StartsWith("Falta enviar 1 jogo. " + reason, desk.Main.Library.FailureText);
        Assert.Equal("Por enviar", Assert.Single(desk.Main.Library.Games).State);

        desk.Library.Before = null;
        await desk.Main.Library.RetryCommand.RunAsync();
        Assert.False(desk.Main.Library.HasFailure);
        Assert.Equal("Na biblioteca", Assert.Single(desk.Main.Library.Games).State);
    }

    [AvaloniaFact]
    public async Task A_new_disk_starts_a_search_of_every_place()
    {
        var inside = Path.Combine(TestDesk.NewDisk.Root, "mine");
        using var desk = await new TestDesk(prepare: state => state.Settings = state.Settings with { Folders = [inside, "/pc/disk/other"] })
            .With(TestDesk.Game("Hades")).ImportAsync();
        Assert.Single(desk.Finder.Calls);
        await desk.NextDiskWatchAsync();
        Assert.Single(desk.Finder.Calls);
        desk.With(TestDesk.Game("Celeste"));

        desk.Places.Connected = [TestDesk.Home, TestDesk.Disk, TestDesk.NewDisk];
        await NextSearchAsync(desk, 2);

        Assert.Equal(
            [TestDesk.Home, TestDesk.Disk, TestDesk.NewDisk, new SearchPlace(inside, PlaceKind.Folder), new SearchPlace("/pc/disk/other", PlaceKind.Folder)],
            desk.Finder.Calls[1]);
        Assert.Equal(["Celeste", "Hades"], desk.Main.Library.Games.Select(game => game.Title));
    }

    [AvaloniaFact]
    public async Task A_removed_disk_takes_no_game_and_is_searched_again_when_it_is_back()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades"), TestDesk.Game("Celeste")).ImportAsync();
        desk.Finder.Games.Clear();

        desk.Places.Connected = [TestDesk.Home];
        await desk.NextDiskWatchAsync();
        Assert.Single(desk.Finder.Calls);
        await desk.Session.SearchAsync();

        Assert.Equal([TestDesk.Home], desk.Finder.Calls[^1]);
        Assert.All(desk.State.Games, game => Assert.Equal(LocalGameStatus.InLibrary, game.Status));
        Assert.Equal(2, desk.Main.Library.Games.Count);
        desk.Places.Connected = [TestDesk.Home, TestDesk.Disk];
        await NextSearchAsync(desk, 3);
        Assert.Equal([TestDesk.Home, TestDesk.Disk], desk.Finder.Calls[^1]);
    }

    [AvaloniaFact]
    public async Task A_disk_unplugged_during_the_search_is_told_and_searched_when_it_is_back()
    {
        using var desk = new TestDesk(isLinked: false).With(TestDesk.Game("Hades"));
        desk.Finder.Hold();
        await desk.Main.StartAsync();
        await desk.Link.LinkCommand.RunAsync();
        desk.Link.FindGamesCommand.Execute(null);
        await TestDesk.Until(() => desk.Finder.Calls.Count == 1);
        desk.Places.Connected = [TestDesk.Home];
        desk.Finder.Finish();
        await TestDesk.Until(() => desk.Session.Work == SessionWork.None);

        Assert.True(desk.Main.FirstImport.HasLostDisk);
        Assert.Equal("Desligado", desk.Main.FirstImport.Places[1].StatusText);
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Hades").Status);
        desk.Places.Connected = [TestDesk.Home, TestDesk.Disk];
        await NextSearchAsync(desk, 2);
        Assert.Equal([TestDesk.Home, TestDesk.Disk], desk.Finder.Calls[1]);
        Assert.False(desk.Main.FirstImport.HasLostDisk);
    }

    [AvaloniaFact]
    public async Task Before_the_person_agrees_a_new_disk_is_not_searched()
    {
        using var desk = await new TestDesk().StartAsync();
        desk.Places.Connected = [TestDesk.Home, TestDesk.NewDisk];

        await desk.NextDiskWatchAsync();

        Assert.Empty(desk.Finder.Calls);
    }

    [AvaloniaFact]
    public async Task Only_one_search_runs_at_a_time()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).ImportAsync();
        desk.Finder.Hold();
        var first = desk.Main.Preferences.SearchCommand.RunAsync();
        await TestDesk.Until(() => desk.Finder.Calls.Count == 2);

        Assert.False(desk.Main.SearchCommand.CanExecute(null));
        await desk.Main.Library.SearchCommand.RunAsync();
        await desk.Session.SearchAsync();
        desk.Places.Connected = [TestDesk.Home, TestDesk.Disk, TestDesk.NewDisk];
        desk.Desktop.Folder = "/pc/disk/mine";
        await desk.Main.Library.ChooseFolderCommand.RunAsync();
        Assert.Equal(2, desk.Finder.Calls.Count);

        desk.Finder.Finish();
        await first;
        // The folder chosen in the meantime was not forgotten.
        await TestDesk.Until(() => desk.Finder.Calls.Count == 3 && desk.Session.Work == SessionWork.None);
        Assert.Equal(
            [TestDesk.Home, TestDesk.Disk, TestDesk.NewDisk, new SearchPlace("/pc/disk/mine", PlaceKind.Folder)], desk.Finder.Calls[2]);
    }

    [AvaloniaFact]
    public async Task Opening_again_searches_everything_once_without_changing_the_screen()
    {
        using var data = new TemporaryData();
        using (var before = await new TestDesk(data).With(TestDesk.Game("Hades")).ImportAsync())
        {
            Assert.True(new LocalState(data.Folder, before.Log).Settings.HasSearched);
        }

        using var desk = await new TestDesk(data).With(TestDesk.Game("Celeste")).StartAsync();
        desk.Main.IsPreferences = true;
        Assert.Empty(desk.Finder.Calls);

        await NextSearchAsync(desk, 1);
        await desk.NextDiskWatchAsync();

        Assert.Equal([TestDesk.Home, TestDesk.Disk], Assert.Single(desk.Finder.Calls));
        Assert.Same(desk.Main.Preferences, desk.Main.Screen);
        Assert.Equal(2, desk.State.Games.Count);
    }

    [AvaloniaFact]
    public async Task A_first_search_that_was_stopped_does_not_count()
    {
        using var desk = await new TestDesk().StartAsync();
        desk.Finder.Hold();
        var search = desk.Session.SearchAsync();
        await TestDesk.Until(() => desk.Finder.Calls.Count == 1);

        desk.Session.StopSearch();
        await search;

        Assert.False(desk.State.Settings.HasSearched);
    }

    [AvaloniaFact]
    public async Task After_linking_again_the_person_chooses_when_to_search()
    {
        using var desk = new TestDesk(isLinked: false, prepare: state => state.Settings = state.Settings with { HasSearched = true });
        await desk.Main.StartAsync();
        await desk.Link.LinkCommand.RunAsync();

        await desk.NextDiskWatchAsync();
        await desk.NextDiskWatchAsync();
        Assert.Empty(desk.Finder.Calls);

        desk.Places.Connected = [TestDesk.Home, TestDesk.Disk, TestDesk.NewDisk];
        await NextSearchAsync(desk, 1);
    }

    [AvaloniaFact]
    public async Task Stopping_also_forgets_the_search_for_a_new_folder()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).ImportAsync();
        desk.Finder.Hold();
        var search = desk.Session.SearchAsync();
        await TestDesk.Until(() => desk.Finder.Calls.Count == 2);
        await desk.Session.AddFolderAsync("/pc/disk/mine");

        desk.Session.StopSearch();
        await search;

        Assert.Equal(SessionWork.None, desk.Session.Work);
        Assert.Equal(["/pc/disk/mine"], desk.State.Settings.Folders);
    }

    [AvaloniaFact]
    public async Task The_site_cannot_ask_to_wait_more_than_15_minutes()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Library.Before = _ => FakeHandler.Error(429, retryAfter: "86400");

        await desk.ImportAsync();

        await TestDesk.Until(() => desk.Clock.Waits.Any(wait => wait >= TimeSpan.FromMinutes(1)));
        Assert.Equal(TimeSpan.FromMinutes(15), Assert.Single(desk.Clock.Waits, wait => wait >= TimeSpan.FromMinutes(1)));
    }

    [AvaloniaFact]
    public async Task Searching_again_repeats_no_game_and_asks_nothing_twice()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).WithTwoNamed("Prey", 2017, 2006).ImportAsync();
        desk.Doubt("Prey").Picked = desk.Doubt("Prey").Options[^1];
        await desk.Doubts.ConfirmCommand.RunAsync();
        var sent = desk.Library.Handler.Requests.Count;

        await desk.Session.SearchAsync();

        Assert.Equal(sent, desk.Library.Handler.Requests.Count);
        Assert.Equal(2, desk.State.Games.Count);
        Assert.Equal(LocalGameStatus.Skipped, desk.Kept("Prey").Status);
        Assert.False(desk.Doubts.HasOpen);
    }

    [AvaloniaFact]
    public async Task When_the_pc_does_not_know_the_hours_it_says_so()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades", minutes: null), TestDesk.Game("Celeste", minutes: 90)).ImportAsync();

        Assert.True(desk.Main.FirstImport.HasUnknownHours);
        var games = desk.Main.Library.Games.ToDictionary(game => game.Title);
        Assert.Equal("Este PC não as sabe", games["Hades"].HoursFound);
        Assert.Equal("1,5 h", games["Celeste"].HoursFound);
        var sent = desk.Library.Sent(FakeLibrary.Import).SelectMany(group => group).Single(game => FakeLibrary.Title(game) == "Hades");
        Assert.True(!sent.TryGetProperty("minutes", out var minutes) || minutes.ValueKind == System.Text.Json.JsonValueKind.Null);
        desk.Texts.Language = Language.English;
        Assert.Equal("This PC does not know them", games["Hades"].HoursFound);
    }

    [AvaloniaFact]
    public async Task Programs_that_are_not_games_are_in_a_list()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Finder.LeftOut.AddRange(["Proton 9.0", "Wallpaper Engine"]);
        await desk.ImportAsync();

        Assert.Equal("2 programas ficaram de fora", desk.Main.FirstImport.LeftOutText);
        Assert.False(desk.Main.FirstImport.ShowsLeftOutNames);
        desk.Main.FirstImport.ShowsLeftOut = true;
        Assert.True(desk.Main.FirstImport.ShowsLeftOutNames);
        Assert.Equal("Proton 9.0, Wallpaper Engine.", desk.Main.FirstImport.LeftOutNames);
        Assert.Equal("Proton 9.0, Wallpaper Engine.", desk.Main.Preferences.LeftOutNames);
    }

    [AvaloniaFact]
    public async Task A_game_opens_its_page_on_the_site()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);

        await desk.Main.Library.SeeOnSiteCommand.RunAsync();
        Assert.Equal($"http://localhost:8080/library/{desk.Kept("Hades").GameId}", desk.Desktop.Opened[^1].ToString());

        desk.Desktop.HasNoBrowser = true;
        await desk.Main.Library.SeeOnSiteCommand.RunAsync();
        Assert.StartsWith("Não conseguimos abrir o navegador", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task Folders_are_added_and_removed_without_losing_games()
    {
        using var desk = await new TestDesk().With(TestDesk.Game("Hades")).ImportAsync();
        var preferences = desk.Main.Preferences;
        desk.Desktop.Folder = "/pc/disk/mine";
        await preferences.AddFolderCommand.RunAsync();
        await preferences.AddFolderCommand.RunAsync();
        Assert.Equal("Tirar /pc/disk/mine", Assert.Single(preferences.Folders).RemoveName);
        await preferences.SearchCommand.RunAsync();
        Assert.Contains(new SearchPlace("/pc/disk/mine", PlaceKind.Folder), desk.Finder.Calls[^1]);

        await preferences.Folders[0].RemoveCommand.RunAsync();

        Assert.Empty(preferences.Folders);
        Assert.Empty(new LocalState(desk.Data.Folder, desk.Log).Settings.Folders);
        Assert.Single(desk.State.Games);
        desk.Desktop.Folder = null;
        var calls = desk.Finder.Calls.Count;
        await preferences.AddFolderCommand.RunAsync();
        Assert.Equal(calls, desk.Finder.Calls.Count);
    }

    [AvaloniaFact]
    public async Task What_was_left_to_send_goes_when_the_app_opens()
    {
        using var data = new TemporaryData();
        using (var before = new TestDesk(data).With(TestDesk.Game("Hades")))
        {
            before.Library.Before = _ => TestDesk.Offline();
            await before.ImportAsync();
        }

        using var desk = new TestDesk(data);
        desk.Library.Known("Hades", 1);
        await desk.StartAsync();
        await TestDesk.Until(() => desk.Kept("Hades").Status == LocalGameStatus.InLibrary);

        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Empty(desk.Finder.Calls);
    }

    private static async Task NextSearchAsync(TestDesk desk, int count)
    {
        // The watch can still be on its way to the next wait.
        for (var i = 0; i < 200 && desk.Finder.Calls.Count < count; i++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(15));
            await Task.Delay(5, Token);
        }

        await TestDesk.Until(() => desk.Finder.Calls.Count == count && desk.Session.Work == SessionWork.None);
    }
}
