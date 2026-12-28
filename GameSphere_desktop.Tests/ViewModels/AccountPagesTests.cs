using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Adding a game, Steam, the contact and the PCs of the account.</summary>
[Collection(nameof(TestDesk))]
public sealed class AccountPagesTests
{
    public AccountPagesTests() => Texts.Shared.Language = Language.Portuguese;

    private static async Task<TestDesk> RemovedAsync(FoundGame found)
    {
        var desk = new TestDesk(isLinked: false).With(found);
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await TestDesk.Until(() => desk.Session.Library.Library is not null && !desk.Session.Library.IsReading);
        desk.Server.Site.Games.Clear();
        await desk.Session.ForgetGameAsync(desk.Kept(found.Title).GameId!.Value);
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        return desk;
    }

    private static async Task<AddGameViewModel> AddPageAsync(TestDesk desk, string query)
    {
        desk.Main.ShowAddGame();
        var add = desk.Main.AddGame;
        add.Query = query;
        await add.SearchCommand.RunAsync();
        return add;
    }

    [AvaloniaFact]
    public async Task A_game_of_the_catalogue_is_added_as_on_the_site_and_its_page_opens()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Games.RemoveAll(game => game.Title == "Hades");
        var add = await AddPageAsync(desk, "Hades");
        add.Results[0].IsChosen = true;

        await add.AddCommand.RunAsync();

        var sent = Assert.Single(desk.Server.Others.Added);
        Assert.Equal(("Hades", SiteCardColor.Slate, SiteGameStatus.Backlog, (int?)1),
            (sent.Title, sent.CardColor, sent.Status, sent.CatalogId));
        Assert.Equal(new DateOnly(2020, 9, 17), sent.ReleaseDate);
        Assert.Same(desk.Main.Library, desk.Main.Screen);
        Assert.Equal(LibraryPage.Game, desk.Main.Library.Page);
        Assert.Equal("Hades", desk.Main.Library.Sheet.Title);
    }

    [AvaloniaFact]
    public async Task By_hand_the_date_is_checked_and_a_taken_title_is_said()
    {
        using var desk = await SiteScreens.SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        Assert.True(add.ByHand);
        Assert.Equal("Farol da Ilha", add.Title);

        add.Date = "31/02/2020";
        await add.AddCommand.RunAsync();
        Assert.True(add.HasDateError);
        Assert.Empty(desk.Server.Others.Added);

        (add.Date, add.Title) = ("", "Celeste");
        await add.AddCommand.RunAsync();
        Assert.Equal("Já tens um jogo com este título na biblioteca.", add.Error);
    }

    [AvaloniaFact]
    public async Task A_game_that_arrived_without_an_answer_is_not_called_a_failure()
    {
        using var desk = await SiteScreens.SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        desk.Server.Others.Before = what =>
        {
            if (!what.StartsWith("add", StringComparison.Ordinal))
            {
                return Task.CompletedTask;
            }

            desk.Server.Others.Keep("Farol da Ilha");
            return Task.FromException(new ApiException(ApiFailure.Offline));
        };

        await add.AddCommand.RunAsync();

        Assert.False(add.HasError);
        Assert.Equal("Farol da Ilha", desk.Main.Library.Sheet.Title);
    }

    [AvaloniaFact]
    public async Task Adding_by_hand_a_removed_game_links_it_again()
    {
        using var desk = await RemovedAsync(TestDesk.Game("Farol de Inverno"));
        var add = await AddPageAsync(desk, "Farol de Inverno");

        await add.AddCommand.RunAsync();

        var kept = desk.Kept("Farol de Inverno");
        Assert.Equal((false, LocalGameStatus.InLibrary), (kept.IsRemoved, kept.Status));
        Assert.Equal(desk.Server.Site.Games.Single().Id, kept.GameId);
    }

    [AvaloniaFact]
    public async Task Importing_from_Steam_a_removed_game_clears_its_mark()
    {
        using var desk = await RemovedAsync(TestDesk.Game("GRIS"));
        desk.Main.ShowSteamGames();
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        desk.Main.SteamGames.Rows.Single(row => row.Name == "GRIS").IsPicked = true;

        await desk.Main.SteamGames.ImportCommand.RunAsync();

        await TestDesk.Until(() => !desk.Session.IsSending);
        Assert.False(desk.Kept("GRIS").IsRemoved);
        Assert.NotEqual(LocalGameStatus.Skipped, desk.Kept("GRIS").Status);
        Assert.Same(desk.Main.Library, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task A_removed_game_ticked_in_the_Epic_list_loses_its_mark()
    {
        using var desk = await RemovedAsync(TestDesk.Game("GRIS"));
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Library(("gris", "GRIS", false));
        desk.EpicAnswer = () => Sync.FakeHandler.Json("""[{"artifactId":"gris","totalTime":14400}]""");
        await desk.Session.Stores.LinkEpicAsync();
        desk.Main.ShowEpicGames();
        await TestDesk.Until(() => !desk.Main.EpicGames.IsLoading);
        desk.Main.EpicGames.PickAllCommand.Execute(null);

        await desk.Main.EpicGames.JoinCommand.RunAsync();

        await TestDesk.Until(() => !desk.Session.IsSending);
        Assert.False(desk.Kept("GRIS").IsRemoved);
    }

    [AvaloniaFact]
    public async Task Steam_games_go_in_batches_and_a_failure_keeps_the_rest_picked()
    {
        using var desk = await SiteScreens.SceneAsync();
        var others = desk.Server.Others;
        others.Owned.Clear();
        others.Owned.AddRange(Enumerable.Range(1, 150).Select(i => new SteamOwnedGame(i, $"Game {i:000}", i, false)));
        desk.Main.ShowSteamGames();
        var page = desk.Main.SteamGames;
        await TestDesk.Until(() => !page.IsLoading);
        foreach (var row in page.Rows)
        {
            row.IsPicked = true;
        }

        others.Before = what => what == "steam import 50"
            ? Task.FromException(new ApiException(ApiFailure.Limited, status: 429))
            : Task.CompletedTask;

        await page.ImportCommand.RunAsync();

        Assert.Equal(100, Assert.Single(others.Imports).Count);
        Assert.Equal(50, page.Rows.Count(row => row.IsPicked));
        Assert.StartsWith("Entraram 100 jogos.", page.Error);
        Assert.Same(page, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task Choosing_the_Steam_game_asks_first_only_when_there_are_hours_from_Steam()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Hours);
        var id = desk.Server.Site.Games[0].Id;

        async Task ChooseAsync()
        {
            desk.Main.Library.Sheet.Edit.ChooseSteamGameCommand.Execute(null);
            await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
            Assert.True(desk.Main.SteamGames.IsPicking);
            await desk.Main.SteamGames.Rows.Single(row => row.Name == "Celeste").UseCommand.RunAsync();
        }

        await ChooseAsync();
        Assert.False(desk.Main.HasDialog);
        Assert.Contains($"steam game {id} 10", desk.Server.Changes.Asked);
        Assert.Same(desk.Main.Library, desk.Main.Screen);
        await TestDesk.Until(() => !desk.Session.Library.IsReading && !desk.Session.Library.IsReadingGame);
        desk.Server.Changes.Asked.Clear();

        await ChooseAsync();
        Assert.Equal("Mudar o jogo da Steam?", desk.Main.Dialog!.Title);
        Assert.Empty(desk.Server.Changes.Asked);
        await desk.Main.ConfirmDialogCommand.RunAsync();
        Assert.Contains($"steam game {id} 10", desk.Server.Changes.Asked);
        Assert.Same(desk.Main.Library, desk.Main.Screen);
    }

    private static async Task<ContactViewModel> ContactAsync(TestDesk desk)
    {
        desk.Main.ShowContact();
        var contact = desk.Main.Contact;
        contact.Game = contact.Games.Single(game => game.Text == "Hades");
        await TestDesk.Until(() => !contact.IsReadingSaves);
        return contact;
    }

    [AvaloniaFact]
    public async Task The_permission_for_the_save_is_only_for_one_choice()
    {
        using var desk = await SiteScreens.SceneAsync();
        var contact = await ContactAsync(desk);
        Assert.False(contact.IncludeSave);
        contact.IncludeSave = true;

        contact.Version = contact.Versions[^1];
        Assert.False(contact.IncludeSave);
        contact.Version = contact.Versions[0];
        contact.IncludeSave = true;
        contact.Subject = contact.Subjects[1];
        Assert.False(contact.IncludeSave);
        contact.Message = "Something is broken here.";
        await contact.SendCommand.RunAsync();

        Assert.Equal(new ContactMessage(ContactSubject.Bug, null, null, "Something is broken here.", false),
            Assert.Single(desk.Server.Others.Messages));
        Assert.True(contact.IsSent);
    }

    [AvaloniaTheory]
    [InlineData("contact_unconfirmed", 503, "Não conseguimos confirmar o envio. A mensagem pode já ter seguido.")]
    [InlineData("contact_daily_limit", 429, "Chegaste ao limite de mensagens em 24 horas. Tenta de novo mais tarde.")]
    [InlineData("contact_save_too_large", 413,
        "O save é grande demais para ir em anexo, mesmo comprimido. A mensagem ainda não foi enviada.")]
    public async Task A_message_that_fails_keeps_its_text_and_is_not_sent_again_by_itself(string code, int status, string said)
    {
        using var desk = await SiteScreens.SceneAsync();
        var contact = await ContactAsync(desk);
        contact.Message = "The save does not work.";
        contact.IncludeSave = true;
        desk.Server.Others.Before = what => what == "contact"
            ? Task.FromException(new ApiException(ApiFailure.Server, code, status: status))
            : Task.CompletedTask;

        await contact.SendCommand.RunAsync();

        Assert.Equal(said, contact.Error);
        Assert.Equal("The save does not work.", contact.Message);
        Assert.False(contact.IsSent);
        Assert.Single(desk.Server.Others.Messages);
        Assert.Equal(status == 413, contact.IsTooLarge);
        if (contact.IsTooLarge)
        {
            desk.Server.Others.Before = _ => Task.CompletedTask;
            await contact.SendWithoutCommand.RunAsync();
            Assert.False(desk.Server.Others.Messages[^1].IncludeSave);
            Assert.True(contact.IsSent);
        }
    }

    [AvaloniaFact]
    public async Task This_PC_is_marked_and_comes_first()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Main.ShowPcs();
        await TestDesk.Until(() => !desk.Main.Pcs.IsLoading);

        Assert.Equal(["Sala (este PC)", "Portátil"], desk.Main.Pcs.Rows.Select(row => row.Name));
        Assert.Equal([true, false], desk.Main.Pcs.Rows.Select(row => row.IsThis));
        desk.Main.Pcs.UnlinkCommand.Execute(null);
        Assert.True(desk.Main.HasDialog);
    }
}
