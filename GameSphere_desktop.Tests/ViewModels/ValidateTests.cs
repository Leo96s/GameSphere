using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The screen of the folders outside the stores.</summary>
[Collection(nameof(TestDesk))]
public sealed class ValidateTests
{
    internal static async Task<TestDesk> FoundAsync(Texts? texts, params string[] titles)
    {
        var desk = new TestDesk(texts: texts);
        desk.Finder.Games.AddRange(titles.Select(title => TestDesk.Game(title, store: GameStore.Folder, asks: true)));
        await desk.ImportAsync();
        return desk;
    }

    internal static ValidateViewModel Screen(TestDesk desk, Action? back = null) =>
        new(desk.Session, desk.Texts, desk.Desktop, desk.Main.Announcer, desk.Doubts, back ?? (() => { }));

    private static LooseRow Row(ValidateViewModel screen, string title) => Assert.Single(screen.Rows, row => row.Title == title);

    [AvaloniaFact]
    public async Task Several_are_picked_renamed_and_added_at_once()
    {
        using var desk = await FoundAsync(null, "Split_v2", "Two", "Later");
        desk.Library.Known("Split Fiction", 5);
        desk.Library.Known("Two", 6);
        var screen = Screen(desk);
        Assert.Equal(("Escolhe uma ou mais pastas.", "Juntar jogos", false),
            (screen.Status, screen.JoinText, screen.JoinCommand.CanExecute(null)));

        Row(screen, "Split_v2").Name = "  Split Fiction ";
        Row(screen, "Split_v2").IsPicked = true;
        Row(screen, "Two").IsPicked = true;
        Assert.Equal(("2 de 3 escolhidas", "Juntar 2 jogos"), (screen.Status, screen.JoinText));
        await screen.JoinCommand.RunAsync();

        Assert.Equal("Later", Assert.Single(screen.Rows).Title);
        Assert.Equal(["Split Fiction", "Two"], desk.Library.SentTitles(FakeLibrary.Import));
        Assert.Equal("Confirmado: 2 jogos.", desk.Main.Announcer.Text);
        Assert.False(screen.HasUnsent);
    }

    [AvaloniaFact]
    public async Task A_name_that_is_empty_or_too_long_has_its_error_and_nothing_goes()
    {
        using var desk = await FoundAsync(null, "One", "Two", "Three");
        var screen = Screen(desk);
        LooseRow? focused = null;
        screen.NameRefused += row => focused = row;
        screen.PickAllCommand.Execute(null);
        Row(screen, "Two").Name = "   ";
        Row(screen, "Three").Name = new string('a', 201);

        await screen.JoinCommand.RunAsync();

        Assert.Null(Row(screen, "One").Error);
        Assert.Equal("Escreve o nome do jogo.", Row(screen, "Two").Error);
        Assert.Equal("O nome pode ter até 200 caracteres.", Row(screen, "Three").Error);
        Assert.Same(Row(screen, "Two"), focused);
        Assert.Equal(3, desk.Session.ToValidate.Count);
        Assert.Empty(desk.Library.Handler.Requests);
        Row(screen, "Two").Name = "Two";
        Assert.Null(Row(screen, "Two").Error);
    }

    [AvaloniaFact]
    public async Task A_new_search_keeps_the_name_being_typed_and_the_choices()
    {
        using var desk = await FoundAsync(null, "One");
        var screen = Screen(desk);
        var row = Row(screen, "One");
        row.Name = "My own na";
        row.IsPicked = true;

        desk.Finder.Games.Add(TestDesk.Game("Two", store: GameStore.Folder, asks: true));
        await desk.Session.SearchAsync();

        Assert.Same(row, screen.Rows[0]);
        Assert.Equal(("My own na", true, 2), (row.Name, row.IsPicked, screen.Rows.Count));
    }

    [AvaloniaFact]
    public async Task What_is_not_a_game_goes_away_and_is_not_sent()
    {
        using var desk = await FoundAsync(null, "Vortex", "Mono", "Game");
        var screen = Screen(desk);
        Row(screen, "Vortex").IsPicked = true;
        Assert.Equal("Não é um jogo", screen.RejectText);
        Row(screen, "Mono").IsPicked = true;
        Assert.Equal("Não são jogos", screen.RejectText);

        await screen.RejectCommand.RunAsync();

        Assert.Equal("Game", Assert.Single(screen.Rows).Title);
        Assert.Equal(LocalGameStatus.Skipped, desk.Kept("Vortex").Status);
        Assert.Empty(desk.Library.Handler.Requests);
        Assert.Contains("Definições", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_it_says_what_is_left_to_send_and_sends_it_on_retry()
    {
        using var desk = await FoundAsync(new Texts(Language.English), "Game");
        desk.Library.Known("Game", 5);
        desk.Library.Before = _ => TestDesk.Offline();
        var screen = Screen(desk);
        screen.PickAllCommand.Execute(null);

        await screen.JoinCommand.RunAsync();

        Assert.True(screen.IsEmpty);
        Assert.Equal("Offline. Still to be sent: Game. They go out when the connection is back.", screen.UnsentText);
        Assert.Equal("Confirmed. It goes out when you are back online.", desk.Main.Announcer.Text);
        desk.Library.Before = null;
        await screen.RetryCommand.RunAsync();
        Assert.False(screen.HasUnsent);
    }

    [AvaloniaFact]
    public async Task A_name_that_leaves_a_doubt_asks_which_one()
    {
        using var desk = await FoundAsync(null, "Tomb Raider");
        desk.Library.Doubtful("Tomb Raider", FakeLibrary.Entry(1, "Tomb Raider", 1996), FakeLibrary.Entry(2, "Tomb Raider", 2013));
        var screen = Screen(desk);
        Assert.False(screen.HasDoubts);
        screen.Rows[0].IsPicked = true;

        await screen.JoinCommand.RunAsync();

        Assert.True(screen.HasDoubts);
        Assert.False(screen.ShowsEmptyTitle);
        Assert.Equal("Confirmado. Falta dizeres qual é Tomb Raider.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task The_folder_is_opened_and_failing_to_open_it_is_said()
    {
        using var desk = await FoundAsync(null, "One");
        var screen = Screen(desk);

        await screen.Rows[0].OpenCommand.RunAsync();
        Assert.Equal(["/pc/home/games/One"], desk.Desktop.OpenedFolders);

        desk.Desktop.HasNoFileManager = true;
        await screen.Rows[0].OpenCommand.RunAsync();
        Assert.Equal("Não conseguimos abrir a pasta.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task While_searching_it_says_how_many_there_are()
    {
        using var desk = await FoundAsync(null, "One");
        var screen = Screen(desk);
        desk.Finder.Hold();
        var search = desk.Session.SearchAsync();

        Assert.True(screen.IsSearching);
        Assert.Equal("Ainda à procura. 1 pasta até agora.", screen.SearchingText);
        desk.Finder.Finish();
        await search;
        Assert.False(screen.IsSearching);
    }

    [AvaloniaFact]
    public async Task With_nothing_to_validate_a_folder_can_be_chosen_and_back_goes_back()
    {
        var backs = 0;
        using var desk = await FoundAsync(null);
        var screen = Screen(desk, () => backs++);
        Assert.True(screen.IsEmpty);
        Assert.True(screen.ShowsEmptyTitle);
        desk.Desktop.Folder = "/pc/games";

        await screen.ChooseFolderCommand.RunAsync();
        screen.BackCommand.Execute(null);

        Assert.Contains("/pc/games", desk.Session.Settings.Folders);
        Assert.Equal(1, backs);
    }
}
