using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the library, the page of a game and the account say and do.</summary>
[Collection(nameof(TestDesk))]
public sealed class LibraryScreenTests
{
    // The screens of the site scenes read the shared texts.
    public LibraryScreenTests() => Texts.Shared.Language = Language.Portuguese;

    private static List<string> Titles(TestDesk desk) => [.. desk.Main.Library.Cards.Select(card => card.Title)];

    private static LibraryCardViewModel Card(TestDesk desk, string title) => desk.Main.Library.Cards.Single(card => card.Title == title);

    [AvaloniaFact]
    public async Task The_cards_are_the_games_of_the_account_with_their_facts_and_signs()
    {
        using var desk = await SiteScreens.SceneAsync();
        var library = desk.Main.Library;

        Assert.Equal(9, library.Cards.Count);
        Assert.Equal("9 jogos, 1 conquista", library.Summary);
        var away = Card(desk, SiteScreens.Away);
        Assert.Equal(("Terminado", "30 h", "por ler", "nenhum", CardSign.None),
            (away.Status, away.Hours, away.Achievements, away.LastSave, away.Sign));
        var hades = Card(desk, "Hades");
        Assert.Equal(("A jogar", "1,5 h", "2/5", "há 4 dias"), (hades.Status, hades.Hours, hades.Achievements, hades.LastSave));
        Assert.Equal((CardSign.Choose, CardSign.Refused), (Card(desk, "Dave the Diver").Sign, Card(desk, "Elden Ring").Sign));

        await desk.PlayAsync("Hades");
        Assert.Equal(CardSign.Playing, Card(desk, "Hades").Sign);
    }

    [AvaloniaFact]
    public async Task The_search_the_filters_and_the_order_are_those_of_the_site()
    {
        using var desk = await SiteScreens.SceneAsync();
        var library = desk.Main.Library;
        Assert.Equal([SiteScreens.Away, "Hades"], Titles(desk)[..2]);

        library.SortChoice = library.Sorts.Single(sort => sort.Value == "title");
        Assert.Equal("Celeste", Titles(desk)[0]);
        library.SortChoice = library.Sorts.Single(sort => sort.Value == "hours");
        Assert.Equal(SiteScreens.Away, Titles(desk)[0]);
        library.Search = "  WILDS ";
        Assert.Equal([SiteScreens.Away], Titles(desk));
        library.Search = "";
        library.StatusChoice = library.Statuses.Single(status => status.Value == "Finished");
        Assert.Equal([SiteScreens.Away], Titles(desk));
        library.GenreChoice = library.Genres.Single(genre => genre.Value == "rpg");
        Assert.True(library.HasNoMatch);

        library.ClearFiltersCommand.Execute(null);
        Assert.Equal((9, false, "hours"), (library.Cards.Count, library.HasNoMatch, library.SortChoice.Value));
        desk.Texts.Language = Language.English;
        Assert.Equal(("All", "Most hours"), (library.StatusChoice.Text, library.SortChoice.Text));
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_kept_library_says_its_date_and_another_failure_says_it_is_the_old_one()
    {
        using var desk = await SiteScreens.SceneAsync();
        var library = desk.Main.Library;
        Assert.False(library.HasSiteNote);
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        await desk.Session.Library.RefreshAsync();

        Assert.StartsWith("Sem ligação. Esta é a biblioteca de ", library.SiteNote);
        Assert.Equal(9, library.Cards.Count);
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));
        await desk.Session.Library.RefreshAsync();
        Assert.Equal("Não conseguimos atualizar a lista. Estás a ver a versão anterior.", library.SiteNote);
        desk.Server.Site.Before = _ => Task.CompletedTask;
        await library.RefreshSiteCommand.RunAsync();
        Assert.False(library.HasSiteNote);
    }

    [AvaloniaFact]
    public async Task While_it_reads_the_first_time_it_says_so_and_a_failure_without_a_copy_says_so_too()
    {
        using var desk = new TestDesk();
        var gate = new TaskCompletionSource();
        desk.Server.Site.Before = _ => gate.Task;
        await desk.StartAsync();
        var library = desk.Main.Library;

        Assert.Equal((true, false, false), (library.IsLoading, library.IsEmpty, library.HasFailed));
        gate.SetException(new ApiException(ApiFailure.Server));
        await TestDesk.Until(() => !desk.Session.Library.IsReading);

        Assert.Equal((false, false, true), (library.IsLoading, library.IsEmpty, library.HasFailed));
    }

    [AvaloniaFact]
    public async Task Folders_outside_the_stores_are_only_a_message_until_they_are_validated()
    {
        using var desk = await Screens.OpenAsync("site, library, loose folders");
        var library = desk.Main.Library;

        Assert.Equal("1 pasta fora das lojas por validar.", library.LooseText);
        Assert.Equal(["Hades"], Titles(desk));
        Assert.DoesNotContain(library.Games, game => game.Title == "Farol de Inverno");

        library.ValidateCommand.Execute(null);
        Assert.Same(desk.Main.Validate, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task The_first_import_says_how_many_folders_wait_and_leads_to_them()
    {
        using var desk = await Screens.OpenAsync("import, loose folders");

        Assert.Equal("1 pasta fora das lojas pode ter jogos. O nome fica neste PC até a validares.", desk.Main.FirstImport.LooseText);
        desk.Main.FirstImport.ValidateCommand.Execute(null);
        Assert.Same(desk.Main.Validate, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task A_folder_said_not_to_be_a_game_comes_back_to_be_validated()
    {
        using var desk = await Screens.OpenAsync("site, library, loose folders");
        await desk.Session.RejectAsync([desk.Kept("Farol de Inverno").Id]);
        desk.Main.IsPreferences = true;
        var skipped = Assert.Single(desk.Main.Preferences.Skipped);
        Assert.Equal("Não é um jogo", skipped.Reason);

        await skipped.AskAgainCommand.RunAsync();

        Assert.Same(desk.Main.Validate, desk.Main.Screen);
        Assert.Equal("Está outra vez por validar.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_game_of_a_store_to_be_confirmed_opens_the_page_of_the_gear()
    {
        using var desk = await Screens.LibraryAsync();
        var library = desk.Main.Library;
        var card = library.Cards.First(found => found.Sign == CardSign.Confirm);

        card.OpenCommand.Execute(null);

        Assert.Equal((true, false, card.Title), (library.ShowsPc, library.CanSeeGame, library.Selected!.Title));
    }

    [AvaloniaFact]
    public async Task The_page_of_a_game_shows_what_the_site_shows()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Achievements);
        var sheet = desk.Main.Library.Sheet;

        Assert.Equal(("Hades", "A jogar, ação, rpg", "1,5 h", "2/5", "100"),
            (sheet.Title, sheet.Meta, sheet.Hours, sheet.Achievements, sheet.Xp));
        Assert.Equal(["Todas 5", "Em curso 1", "Concluídas 2", "Bloqueadas 2"], sheet.Filters.Select(filter => filter.Text));
        var near = sheet.Lines.OfType<AchievementRow>().First();
        Assert.Equal(("Horas jogadas: 20", "Média", "100 XP"), (near.Name, near.DifficultyName, near.Xp));
        Assert.Contains(sheet.Lines.OfType<AchievementHeading>(), heading => heading.Text == "Conquistas da Steam" && heading.Count == "1 / 2");
        Assert.Contains(sheet.Lines.OfType<AchievementHeading>(), heading => heading.Text == "Peixes apanhados");

        sheet.Filter = sheet.Filters.Single(filter => filter.Value == "Locked");
        Assert.Equal(2, sheet.Lines.OfType<AchievementRow>().Count(row => !row.IsNear));

        sheet.Tab = GameTab.Saves;
        var save = Assert.Single(sheet.Saves);
        Assert.Equal(("v1", "slot.sav", true), (save.Version, save.FileName, save.IsNewest));
        sheet.Tab = GameTab.Hours;
        Assert.Equal([("App do PC", "1,5 h", true), ("Escritas por ti", "10 h", false)],
            sheet.Sources.Select(source => (source.Name, source.Hours, source.Counts)));
        sheet.Tab = GameTab.Details;
        Assert.Equal(("21 h", "34 h", "58 h", "8/10"), (sheet.Story, sheet.Normal, sheet.Complete, sheet.Score));

        desk.Texts.Language = Language.English;
        Assert.Equal("Playing, action, rpg", sheet.Meta);

        await sheet.ChangeOnSiteCommand.RunAsync();
        Assert.Equal("http://localhost:8080/library/1", desk.Desktop.Opened[^1].ToString());
    }

    [AvaloniaFact]
    public async Task Icons_of_steam_are_asked_for_only_when_shown()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Achievements);
        Assert.Empty(desk.Icons);

        var row = desk.Main.Library.Sheet.Lines.OfType<AchievementRow>().First(found => found.Icon.HasUrl);
        _ = row.Icon.Path;

        await TestDesk.Until(() => desk.Icons.Count == 1);
        Assert.Equal("https://shared.akamai.steamstatic.com/a.jpg", desk.Icons[0]);
    }

    [AvaloniaFact]
    public async Task The_page_without_a_connection_says_the_date_or_that_there_is_no_copy()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Achievements);
        var library = desk.Main.Library;
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
        await desk.Session.Library.OpenAsync(1);
        Assert.StartsWith("Sem ligação. Esta é a cópia de ", library.Sheet.NoteText);

        library.BackCommand.Execute(null);
        library.OpenCard(Card(desk, SiteScreens.Away));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);

        Assert.Equal((false, "Sem ligação"), (library.Sheet.HasHero, library.Sheet.BlockTitle));
        Assert.Contains("Ainda não abriste Outer Wilds neste PC", library.Sheet.BlockBody);
    }

    [AvaloniaFact]
    public async Task Unlinking_deletes_the_covers_and_the_icons()
    {
        using var desk = await SiteScreens.SceneAsync();
        var before = desk.ClearedImages;
        desk.Main.IsPreferences = true;
        desk.Main.Preferences.UnlinkCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.True(desk.ClearedImages > before);
    }
}
