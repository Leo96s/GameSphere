using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Cases taken from the contract of PR 5 (items A1 to A3 and A9 to A13), written apart from the implementation.</summary>
[Collection(nameof(TestDesk))]
public sealed class AccountPagesIndependentTests
{
    public AccountPagesIndependentTests() => Texts.Shared.Language = Language.Portuguese;

    private static Task<TestDesk> SceneAsync() => SiteScreens.SceneAsync();

    private static Func<string, Task> Failing(string prefix, ApiException failure) => what =>
        what.StartsWith(prefix, StringComparison.Ordinal) ? Task.FromException(failure) : Task.CompletedTask;

    private static TaskCompletionSource Hold(TestDesk desk, string prefix)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desk.Server.Others.Before = what => what.StartsWith(prefix, StringComparison.Ordinal) ? gate.Task : Task.CompletedTask;
        return gate;
    }

    private static int Times(TestDesk desk, string prefix)
    {
        lock (desk.Server.Others.Asked)
        {
            return desk.Server.Others.Asked.Count(what => what.StartsWith(prefix, StringComparison.Ordinal));
        }
    }

    private static Task AskedAsync(TestDesk desk, string prefix, int times = 1) =>
        TestDesk.Until(() => Times(desk, prefix) >= times, $"asked {prefix}");

    private static async Task UnlinkAsync(TestDesk desk)
    {
        desk.Main.Preferences.UnlinkCommand.Execute(null);
        await desk.Main.ConfirmDialogCommand.RunAsync();
        await TestDesk.Until(() => !desk.Session.IsLinked);
    }

    // ---- A9: add a game

    private static async Task<AddGameViewModel> AddPageAsync(TestDesk desk, string query)
    {
        desk.Main.ShowAddGame();
        desk.Main.AddGame.Query = query;
        await desk.Main.AddGame.SearchCommand.RunAsync();
        return desk.Main.AddGame;
    }

    [AvaloniaFact]
    public async Task A_catalogue_game_keeps_its_data_and_the_chosen_status()
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Catalog.Clear();
        desk.Server.Others.Catalog.Add(new(7, "Braid Nova", "A solar system.", ["adventure", "puzzle"], new DateOnly(2019, 5, 28), null));
        var add = await AddPageAsync(desk, "Braid");
        add.Status = add.Statuses.Single(status => status.Value == nameof(SiteGameStatus.Finished));

        await add.AddCommand.RunAsync();

        var sent = Assert.Single(desk.Server.Others.Added);
        Assert.Equal(("Braid Nova", "A solar system.", SiteCardColor.Slate, SiteGameStatus.Finished, (int?)7),
            (sent.Title, sent.Description, sent.CardColor, sent.Status, sent.CatalogId));
        Assert.Equal(["adventure", "puzzle"], sent.Genres);
        Assert.Equal(new DateOnly(2019, 5, 28), sent.ReleaseDate);
        Assert.Equal("Braid Nova", desk.Main.Library.Sheet.Title);
        Assert.Equal("Braid Nova está na biblioteca.", desk.Main.Announcer.Text);
    }

    [AvaloniaTheory]
    [InlineData("29/02/2021")]
    [InlineData("31/04/2020")]
    [InlineData("01/13/2020")]
    [InlineData("00/01/2020")]
    [InlineData("2020-01-01")]
    [InlineData("01/01/20")]
    [InlineData("amanhã")]
    public async Task A_date_that_does_not_exist_is_refused_and_keeps_what_was_typed(string date)
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        add.Date = date;

        await add.AddCommand.RunAsync();

        Assert.True(add.HasDateError);
        Assert.Equal((date, "Farol da Ilha"), (add.Date, add.Title));
        Assert.Empty(desk.Server.Others.Added);
    }

    [AvaloniaFact]
    public async Task By_hand_a_leap_day_and_200_characters_are_sent_whole()
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        (add.Title, add.Date) = ($"  {new string('a', 200)}  ", "29/02/2024");

        await add.AddCommand.RunAsync();

        var sent = Assert.Single(desk.Server.Others.Added);
        Assert.Equal(new string('a', 200), sent.Title);
        Assert.Equal(new DateOnly(2024, 2, 29), sent.ReleaseDate);
        Assert.Equal((string.Empty, (int?)null, SiteCardColor.Slate), (sent.Description, sent.CatalogId, sent.CardColor));
        Assert.Empty(sent.Genres);
    }

    [AvaloniaFact]
    public async Task An_uncertain_add_is_said_after_reading_and_is_never_sent_again_by_itself()
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        desk.Server.Others.Before = Failing("add", new ApiException(ApiFailure.Server));

        await add.AddCommand.RunAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReading);

        Assert.True(add.HasError);
        Assert.Equal("Farol da Ilha", add.Title);
        Assert.Same(add, desk.Main.Screen);
        Assert.Equal(1, Times(desk, "add"));
        Assert.True(add.AddCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Pressing_add_twice_sends_once()
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        var gate = Hold(desk, "add");

        add.AddCommand.Execute(null);
        add.AddCommand.Execute(null);
        await AskedAsync(desk, "add");
        Assert.False(add.AddCommand.CanExecute(null));
        gate.SetResult();
        await TestDesk.Until(() => desk.Main.Screen == desk.Main.Library);

        Assert.Equal(1, Times(desk, "add"));
    }

    [AvaloniaFact]
    public async Task A_search_answer_of_an_opening_that_was_left_does_not_fill_the_new_page()
    {
        using var desk = await SceneAsync();
        var gate = Hold(desk, "catalog");
        desk.Main.ShowAddGame();
        desk.Main.AddGame.Query = "Hades";
        var search = desk.Main.AddGame.SearchCommand.RunAsync();
        await AskedAsync(desk, "catalog");

        desk.Main.AddGame.BackCommand.Execute(null);
        desk.Main.ShowAddGame();
        gate.SetResult();
        await search;

        Assert.Empty(desk.Main.AddGame.Results);
        Assert.False(desk.Main.AddGame.ShowsResults);
        Assert.Equal(string.Empty, desk.Main.AddGame.Query);
    }

    [AvaloniaFact]
    public async Task After_leaving_during_a_slow_search_a_new_search_still_works()
    {
        using var desk = await SceneAsync();
        var gate = Hold(desk, "catalog Hades");
        desk.Main.ShowAddGame();
        desk.Main.AddGame.Query = "Hades";
        var slow = desk.Main.AddGame.SearchCommand.RunAsync();
        await AskedAsync(desk, "catalog");
        desk.Main.AddGame.BackCommand.Execute(null);
        desk.Main.ShowAddGame();

        desk.Main.AddGame.Query = "Celeste";
        var canSearch = desk.Main.AddGame.SearchCommand.CanExecute(null);
        gate.SetResult();
        await slow;

        Assert.True(canSearch, "The search button of a new page is dead while an old search runs.");
    }

    [AvaloniaFact]
    public async Task A_late_add_does_not_take_the_person_out_of_the_page_where_they_went()
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        var gate = Hold(desk, "add");
        var running = add.AddCommand.RunAsync();
        await AskedAsync(desk, "add");

        add.BackCommand.Execute(null);
        desk.Main.IsPreferences = true;
        gate.SetResult();
        await running;

        Assert.Same(desk.Main.Preferences, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task An_add_that_answers_after_the_PC_was_unlinked_is_dropped()
    {
        using var desk = await SceneAsync();
        var add = await AddPageAsync(desk, "Farol da Ilha");
        var gate = Hold(desk, "add");
        var running = add.AddCommand.RunAsync();
        await AskedAsync(desk, "add");

        await UnlinkAsync(desk);
        var screen = desk.Main.Screen;
        gate.SetResult();
        await running;

        Assert.Same(screen, desk.Main.Screen);
        Assert.NotEqual("Farol da Ilha está na biblioteca.", desk.Main.Announcer.Text);
    }

    // ---- A10: Steam

    private static async Task<SteamViewModel> SteamAsync(TestDesk desk)
    {
        desk.Main.ShowSteam();
        await TestDesk.Until(() => !desk.Main.Steam.IsLoading);
        return desk.Main.Steam;
    }

    [AvaloniaTheory]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(true, true, false, false, true)]
    public async Task Steam_says_if_it_is_missing_not_linked_or_linked(
        bool available, bool linked, bool notAvailable, bool notLinked, bool isLinked)
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Steam = new(available, linked, null, 0);

        var steam = await SteamAsync(desk);

        Assert.Equal((notAvailable, notLinked, isLinked), (steam.IsNotAvailable, steam.IsNotLinked, steam.IsLinked));
    }

    [AvaloniaTheory]
    [InlineData("steam_private", 400, "A Steam não mostra as horas.")]
    [InlineData("steam_unavailable", 503, "A Steam não respondeu")]
    public async Task An_update_that_fails_is_said_and_not_announced_as_done(string code, int status, string said)
    {
        using var desk = await SceneAsync();
        var steam = await SteamAsync(desk);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected, code, status: status));

        await steam.UpdateCommand.RunAsync();

        Assert.StartsWith(said, steam.Status);
        Assert.True(steam.IsWarn);
        Assert.NotEqual(Texts.Shared[TextKey.HoursUpdated], desk.Main.Announcer.Text);
        Assert.True(steam.CanUpdate);
    }

    [AvaloniaFact]
    public async Task An_update_refused_for_asking_too_much_is_not_announced_as_done()
    {
        using var desk = await SceneAsync();
        var steam = await SteamAsync(desk);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Limited, status: 429));

        await steam.UpdateCommand.RunAsync();

        Assert.True(steam.IsWarn);
        Assert.NotEqual(Texts.Shared[TextKey.HoursUpdated], desk.Main.Announcer.Text);
        Assert.True(steam.CanUpdate);
    }

    [AvaloniaFact]
    public async Task An_update_brings_the_number_that_still_waits_for_achievements()
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Steam = new(true, true, null, 5);
        var steam = await SteamAsync(desk);
        Assert.EndsWith("5 à espera de ler as conquistas.", steam.Games);
        desk.Server.Others.Steam = new(true, true, null, 1);

        await steam.UpdateCommand.RunAsync();

        Assert.EndsWith("1 à espera de ler as conquistas.", steam.Games);
        Assert.Equal("Horas atualizadas.", desk.Main.Announcer.Text);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, TextKey.SteamStatusOffline)]
    [InlineData(ApiFailure.Server, TextKey.SteamNoStatus)]
    public async Task A_status_that_cannot_be_read_offers_to_try_again(ApiFailure failure, TextKey said)
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Before = Failing("steam status", new ApiException(failure));
        var steam = await SteamAsync(desk);
        Assert.True(steam.HasFailed);
        Assert.False(steam.IsLinked || steam.IsNotLinked);
        Assert.Equal(Texts.Shared[said], steam.FailedBody);
        desk.Server.Others.Before = _ => Task.CompletedTask;

        await steam.RetryCommand.RunAsync();

        Assert.True(steam.IsLinked);
        Assert.False(steam.HasFailed);
    }

    [AvaloniaFact]
    public void The_Steam_text_never_names_the_password_in_either_language()
    {
        Assert.Contains("A app nunca vê os teus dados de entrada.", new Texts(Language.Portuguese)[TextKey.SteamLinkBody]);
        Assert.Contains("The app never sees your sign-in details.", new Texts(Language.English)[TextKey.SteamLinkBody]);
    }

    // ---- A11: Steam games

    private static async Task<SteamGamesViewModel> GamesAsync(TestDesk desk, int count, int inLibrary = 0)
    {
        desk.Server.Others.Owned.Clear();
        desk.Server.Others.Owned.AddRange(
            Enumerable.Range(1, count).Select(i => new SteamOwnedGame(i, $"Game {i:0000}", count - i, i <= inLibrary)));
        desk.Main.ShowSteamGames();
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        return desk.Main.SteamGames;
    }

    private static void PickAll(SteamGamesViewModel page)
    {
        foreach (var row in page.Rows)
        {
            row.IsPicked = true;
        }
    }

    [AvaloniaFact]
    public async Task Hundreds_of_games_go_in_batches_of_100_and_those_in_the_library_are_not_offered()
    {
        using var desk = await SceneAsync();
        var page = await GamesAsync(desk, 360, inLibrary: 10);
        Assert.Equal(350, page.Rows.Count);
        PickAll(page);

        await page.ImportCommand.RunAsync();

        Assert.Equal([100, 100, 100, 50], desk.Server.Others.Imports.Select(batch => batch.Count));
        Assert.Equal(350, desk.Server.Others.Imports.SelectMany(batch => batch).Distinct().Count());
        Assert.DoesNotContain(desk.Server.Others.Imports.SelectMany(batch => batch), id => id <= 10);
        Assert.Equal("350 jogos da Steam na biblioteca.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task Searching_keeps_what_is_ticked_and_imports_the_hidden_ones_too()
    {
        using var desk = await SceneAsync();
        var page = await GamesAsync(desk, 300);
        page.Rows[0].IsPicked = true;

        page.Search = " game 0299 ";
        Assert.Single(page.Rows).IsPicked = true;
        page.Search = "nothing like this";
        Assert.True(page.HasNoMatch);
        Assert.True(page.ImportCommand.CanExecute(null));
        Assert.Equal("Juntar 2 jogos", page.ImportText);
        await page.ImportCommand.RunAsync();

        Assert.Equal([1, 299], Assert.Single(desk.Server.Others.Imports).Order());
    }

    [AvaloniaFact]
    public async Task A_failed_second_batch_says_how_many_got_in_and_a_retry_sends_only_the_rest()
    {
        using var desk = await SceneAsync();
        var page = await GamesAsync(desk, 250);
        PickAll(page);
        var batches = 0;
        desk.Server.Others.Before = what => what.StartsWith("steam import", StringComparison.Ordinal) && ++batches == 2
            ? Task.FromException(new ApiException(ApiFailure.Server))
            : Task.CompletedTask;

        await page.ImportCommand.RunAsync();

        Assert.StartsWith("Entraram 100 jogos.", page.Error);
        Assert.Equal(150, page.Rows.Count);
        Assert.All(page.Rows, row => Assert.True(row.IsPicked));
        Assert.Equal(2, batches);

        await page.ImportCommand.RunAsync();

        Assert.Equal([100, 100, 50], desk.Server.Others.Imports.Select(batch => batch.Count));
        Assert.Equal(250, desk.Server.Others.Imports.SelectMany(batch => batch).Distinct().Count());
    }

    [AvaloniaFact]
    public async Task A_late_import_does_not_take_the_person_out_of_the_page_where_they_went()
    {
        using var desk = await SceneAsync();
        var page = await GamesAsync(desk, 3);
        PickAll(page);
        var gate = Hold(desk, "steam import");
        var running = page.ImportCommand.RunAsync();
        await AskedAsync(desk, "steam import");

        page.BackCommand.Execute(null);
        desk.Main.ShowContact();
        desk.Main.Contact.Message = "Something that I am still writing";
        gate.SetResult();
        await running;

        Assert.Same(desk.Main.Contact, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task Coming_back_during_an_import_does_not_keep_offering_what_got_in()
    {
        using var desk = await SceneAsync();
        var page = await GamesAsync(desk, 3);
        PickAll(page);
        var gate = Hold(desk, "steam import");
        var running = page.ImportCommand.RunAsync();
        await AskedAsync(desk, "steam import");

        page.BackCommand.Execute(null);
        desk.Main.ShowSteamGames();
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        gate.SetResult();
        await running;

        Assert.Empty(desk.Main.SteamGames.Rows);
    }

    [AvaloniaFact]
    public async Task A_late_choice_of_the_Steam_game_does_not_take_the_person_out_of_where_they_went()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Hours);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desk.Server.Changes.Before = what =>
            what.StartsWith("steam game", StringComparison.Ordinal) ? gate.Task : Task.CompletedTask;
        desk.Main.Library.Sheet.Edit.ChooseSteamGameCommand.Execute(null);
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        var running = desk.Main.SteamGames.Rows.Single(row => row.Name == "Celeste").UseCommand.RunAsync();
        await TestDesk.Until(() => desk.Server.Changes.Asked.Any(what => what.StartsWith("steam game", StringComparison.Ordinal)));

        desk.Main.SteamGames.BackCommand.Execute(null);
        desk.Main.IsPreferences = true;
        gate.SetResult();
        await running;

        Assert.Same(desk.Main.Preferences, desk.Main.Screen);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, null, "Sem ligação ao site. A lista vem da tua conta.")]
    [InlineData(ApiFailure.Rejected, "steam_private", "A Steam não mostra as horas.")]
    [InlineData(ApiFailure.Limited, null, "O site pediu para esperar.")]
    public async Task A_list_that_cannot_be_read_says_why_and_can_be_read_again(ApiFailure failure, string? code, string said)
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Before = Failing("steam games", new ApiException(failure, code));
        desk.Main.ShowSteamGames();
        var page = desk.Main.SteamGames;
        await TestDesk.Until(() => !page.IsLoading);
        Assert.True(page.HasFailed);
        Assert.False(page.IsEmpty || page.ShowsList || page.ShowsFoot);
        Assert.StartsWith(said, page.FailedBody);
        desk.Server.Others.Before = _ => Task.CompletedTask;

        await page.RetryCommand.RunAsync();

        Assert.Equal(["Terraria", "GRIS", "INSIDE"], page.Rows.Select(row => row.Name));
    }

    // ---- A12: contact

    private static async Task<ContactViewModel> ContactAsync(TestDesk desk)
    {
        desk.Main.ShowContact();
        var contact = desk.Main.Contact;
        contact.Game = contact.Games.Single(game => game.Text == "Hades");
        await TestDesk.Until(() => !contact.IsReadingSaves);
        return contact;
    }

    [AvaloniaTheory]
    [InlineData(9, 0, false)]
    [InlineData(9, 20, false)]
    [InlineData(10, 20, true)]
    [InlineData(2000, 0, true)]
    [InlineData(2001, 0, false)]
    public async Task The_message_has_10_to_2000_characters_once_trimmed(int length, int spaces, bool isSent)
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        var text = new string('a', length);
        var typed = new string(' ', spaces) + text + new string('\n', spaces);
        contact.Message = typed;

        await contact.SendCommand.RunAsync();

        Assert.Equal(isSent, contact.IsSent);
        Assert.Equal(!isSent, contact.HasMessageError);
        if (isSent)
        {
            Assert.Equal(text, Assert.Single(desk.Server.Others.Messages).Message);
        }
        else
        {
            Assert.Empty(desk.Server.Others.Messages);
            Assert.Equal(typed, contact.Message);
        }
    }

    [AvaloniaTheory]
    [InlineData(1, ContactSubject.Bug)]
    [InlineData(2, ContactSubject.Suggestion)]
    public async Task A_bug_or_a_suggestion_carries_no_game_data(int index, ContactSubject subject)
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.IncludeSave = true;
        contact.Subject = contact.Subjects[index];
        Assert.False(contact.ShowsAttach);
        contact.IncludeSave = true;
        contact.Message = "Something is broken here.";

        await contact.SendCommand.RunAsync();

        Assert.Equal(new ContactMessage(subject, null, null, "Something is broken here.", false),
            Assert.Single(desk.Server.Others.Messages));
    }

    [AvaloniaFact]
    public async Task The_permission_goes_off_with_the_game_and_coming_back_to_the_subject()
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.IncludeSave = true;

        contact.Game = contact.Games.Single(game => game.Text == "Celeste");
        Assert.False(contact.IncludeSave);
        await TestDesk.Until(() => !contact.IsReadingSaves);
        contact.IncludeSave = true;
        contact.Subject = contact.Subjects[2];
        contact.Subject = contact.Subjects[0];
        Assert.False(contact.IncludeSave);
        contact.IncludeSave = true;
        desk.Main.ShowContact();

        Assert.False(contact.IncludeSave);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, 0, "Não conseguimos confirmar o envio.")]
    [InlineData(ApiFailure.Server, 500, "Não conseguimos confirmar o envio.")]
    public async Task An_uncertain_send_is_never_repeated_by_itself(ApiFailure failure, int status, string said)
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.Message = "The save does not work.";
        desk.Server.Others.Before = Failing(
            "contact", new ApiException(failure, status: status == 0 ? null : status));

        await contact.SendCommand.RunAsync();
        desk.Server.Others.Before = _ => Task.CompletedTask;
        await desk.Session.Library.RefreshAsync();
        desk.Main.ComeBack();
        await desk.Session.SendAsync();

        Assert.StartsWith(said, contact.Error);
        Assert.Equal("The save does not work.", contact.Message);
        Assert.Single(desk.Server.Others.Messages);
    }

    [AvaloniaFact]
    public async Task A_double_click_sends_one_message()
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.Message = "The save does not work.";
        var gate = Hold(desk, "contact");

        contact.SendCommand.Execute(null);
        contact.SendCommand.Execute(null);
        await AskedAsync(desk, "contact");
        Assert.False(contact.SendCommand.CanExecute(null));
        Assert.Equal("A enviar", contact.SendText);
        gate.SetResult();
        await TestDesk.Until(() => contact.IsSent);

        Assert.Single(desk.Server.Others.Messages);
    }

    [AvaloniaFact]
    public async Task A_late_answer_does_not_mark_a_new_message_as_sent()
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.Message = "The save does not work.";
        var gate = Hold(desk, "contact");
        var running = contact.SendCommand.RunAsync();
        await AskedAsync(desk, "contact");

        contact.BackCommand.Execute(null);
        desk.Main.ShowContact();
        contact.Message = "Another message that stays.";
        gate.SetResult();
        await running;

        Assert.False(contact.IsSent);
        Assert.Equal("Another message that stays.", contact.Message);
    }

    [AvaloniaFact]
    public async Task A_message_answered_after_the_PC_was_unlinked_is_dropped()
    {
        using var desk = await SceneAsync();
        var contact = await ContactAsync(desk);
        contact.Message = "The save does not work.";
        var gate = Hold(desk, "contact");
        var running = contact.SendCommand.RunAsync();
        await AskedAsync(desk, "contact");

        await UnlinkAsync(desk);
        gate.SetResult();
        await running;

        Assert.False(contact.IsSent);
        Assert.False(contact.HasError);
    }

    // ---- A13: PCs

    private static async Task<PcsViewModel> PcsAsync(TestDesk desk)
    {
        desk.Main.ShowPcs();
        await TestDesk.Until(() => !desk.Main.Pcs.IsLoading);
        return desk.Main.Pcs;
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, TextKey.PcsOffline)]
    [InlineData(ApiFailure.Server, TextKey.PcsFailed)]
    public async Task PCs_that_cannot_be_read_can_be_read_again(ApiFailure failure, TextKey said)
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Before = Failing("pcs", new ApiException(failure));
        var pcs = await PcsAsync(desk);
        Assert.True(pcs.HasFailed);
        Assert.False(pcs.ShowsList || pcs.HasOthers || pcs.IsOnlyThis);
        Assert.Equal(Texts.Shared[said], pcs.FailedBody);
        desk.Server.Others.Before = _ => Task.CompletedTask;

        await pcs.RetryCommand.RunAsync();

        Assert.Equal(2, pcs.Rows.Count);
    }

    [AvaloniaFact]
    public async Task Alone_this_PC_says_so_and_in_English_too()
    {
        using var desk = await SceneAsync();
        desk.Server.Others.Pcs.RemoveAll(pc => pc.Id != 1);
        var pcs = await PcsAsync(desk);
        Assert.True(pcs.IsOnlyThis);
        Assert.False(pcs.HasOthers);

        desk.Texts.Language = Language.English;

        var row = Assert.Single(pcs.Rows);
        Assert.Equal(("Sala (this PC)", "Linux. In use now."), (row.Name, row.Detail));
    }

    [AvaloniaFact]
    public async Task Only_this_PC_has_the_button_to_unlink()
    {
        var desk = await SceneAsync();
        desk.Server.Others.Pcs.Add(new(3, new string('W', 60), "windows", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        await PcsAsync(desk);
        using var shown = new ShownWindow(desk, ShownWindow.Smallest);

        var button = Assert.Single(shown.Visible<Button>(), found => found.Content as string == "Desligar");
        Assert.True(((PcRow)button.DataContext!).IsThis);
        Assert.All(shown.Visible<Button>(), found => Assert.True(shown.PlaceOf(found).Right <= ShownWindow.Smallest.Width));
        desk.Dispose();
    }

    [AvaloniaFact]
    public async Task A_PC_with_a_name_that_shows_nothing_does_not_hide_the_list()
    {
        using var desk = await SceneAsync();
        var handler = new Sync.FakeHandler(_ => Sync.FakeHandler.Json(
            """
            [{"id":1,"name":"Sala","platform":"linux","createdAt":"2026-12-01T00:00:00Z","lastUsedAt":"2026-12-01T00:00:00Z"},
             {"id":2,"name":"\u202e","platform":"windows","createdAt":"2026-12-01T00:00:00Z","lastUsedAt":"2026-12-01T00:00:00Z"}]
            """));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new Sync.ManualClock());

        // The server accepts such a name: it only refuses control characters.
        var read = await api.PcsAsync(TestContext.Current.CancellationToken);

        Assert.Contains(read, pc => pc.Id == 1);
    }

    // ---- A3: keyboard

    private static void Focused(ShownWindow shown)
    {
        shown.Settle();
        shown.Settle();
        Assert.True(shown.Focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");
    }

    private static void PressButton(ShownWindow shown, string name)
    {
        var button = Assert.Single(shown.Visible<Button>(), found => found.Content as string == name);
        Assert.True(button.Focus(NavigationMethod.Tab));
        shown.Press(Key.Enter);
    }

    [AvaloniaTheory]
    [InlineData("add")]
    [InlineData("add refused")]
    [InlineData("search")]
    [InlineData("contact sent")]
    [InlineData("contact failed")]
    [InlineData("contact another")]
    [InlineData("steam update")]
    [InlineData("steam retry")]
    [InlineData("pcs retry")]
    [InlineData("games failed")]
    [InlineData("games done")]
    public async Task The_keyboard_is_not_lost_after_an_action(string action)
    {
        var desk = await SceneAsync();
        using var shown = new ShownWindow(desk);
        var others = desk.Server.Others;
        switch (action)
        {
            case "add" or "add refused" or "search":
                (await AddPageAsync(desk, "Farol da Ilha")).Title = action == "add refused" ? "Celeste" : "Farol da Ilha";
                shown.Settle();
                PressButton(shown, action == "search" ? "Procurar" : "Juntar à biblioteca");
                break;
            case "contact sent" or "contact failed" or "contact another":
                (await ContactAsync(desk)).Message = "The save does not work.";
                if (action == "contact failed")
                {
                    others.Before = Failing("contact", new ApiException(ApiFailure.Server));
                }

                shown.Settle();
                PressButton(shown, "Enviar mensagem");
                if (action == "contact another")
                {
                    await TestDesk.Until(() => desk.Main.Contact.IsSent);
                    shown.Settle();
                    PressButton(shown, "Escrever outra mensagem");
                }

                break;
            case "steam update":
                await SteamAsync(desk);
                shown.Settle();
                PressButton(shown, "Atualizar agora");
                break;
            case "steam retry":
                others.Before = Failing("steam status", new ApiException(ApiFailure.Server));
                await SteamAsync(desk);
                others.Before = _ => Task.CompletedTask;
                shown.Settle();
                PressButton(shown, "Tentar de novo");
                break;
            case "pcs retry":
                others.Before = Failing("pcs", new ApiException(ApiFailure.Server));
                await PcsAsync(desk);
                others.Before = _ => Task.CompletedTask;
                shown.Settle();
                PressButton(shown, "Tentar de novo");
                break;
            default:
                var page = await GamesAsync(desk, 3);
                PickAll(page);
                if (action == "games failed")
                {
                    others.Before = Failing("steam import", new ApiException(ApiFailure.Server));
                }

                shown.Settle();
                PressButton(shown, "Juntar 3 jogos");
                break;
        }

        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            shown.Settle();
        }

        Focused(shown);
        desk.Dispose();
    }
}
