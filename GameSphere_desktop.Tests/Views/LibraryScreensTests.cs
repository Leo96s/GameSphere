using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The approved screens of the library, in the real window without a screen.</summary>
[Collection(nameof(TestDesk))]
public sealed class LibraryScreensTests
{
    private static readonly Size Whole = new(1920, 1080);

    public static MatrixTheoryData<string, bool> WideScreens => new(
        ["site, library", "site, game", "site, game, details", "site, library, loose folders", "games, to choose"], [false, true]);

    [AvaloniaTheory]
    [MemberData(nameof(WideScreens))]
    public async Task A_whole_screen_cuts_no_text_and_stays_in_the_middle(string screen, bool isDark)
    {
        using var shown = await ShownWindow.OpenAsync(screen, Whole, isDark ? ThemeVariant.Dark : ThemeVariant.Light);

        Assert.Empty(shown.CutTexts());
        Assert.All(
            shown.Visible<TextBlock>().Where(text => text.Classes.Contains("h1")),
            title => Assert.InRange(shown.PlaceOf(title).Left, 300, 1600));
    }

    [AvaloniaTheory]
    [InlineData(480)]
    [InlineData(1920)]
    public async Task The_top_has_three_sections_the_pause_and_the_account(int width)
    {
        using var shown = await ShownWindow.OpenAsync("site, library", new Size(width, 600));

        Assert.Equal(
            ["Biblioteca", "Conquistas", "Definições"],
            shown.Visible<RadioButton>().Take(3).Select(button => (string)button.Content!));
        var pause = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button) == "Pausar");
        var account = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button).StartsWith("Conta de Rita Test, nível 2"));
        Assert.Equal(width == 480, shown.PlaceOf(pause).Width <= 48);
        Assert.InRange(shown.PlaceOf(account).Right, 0, width);
    }

    [AvaloniaFact]
    public async Task The_account_menu_has_the_name_the_profile_and_the_unlinking()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var account = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button).StartsWith("Conta de "));
        account.Focus(NavigationMethod.Tab);

        shown.Press(Key.Enter);

        Assert.True(account.Flyout!.IsOpen);
        var content = Assert.IsAssignableFrom<Control>(((Flyout)account.Flyout).Content);
        var texts = content.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains("Rita Test", texts);
        Assert.Contains("10 / 50 XP", texts);
        var buttons = content.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(["Ver perfil no site", "Contacto", "Desligar este PC"], buttons.Select(ShownWindow.NameOf));

        shown.Desk.Main.Account.ProfileCommand.Execute(null);
        await TestDesk.Until(() => shown.Desk.Desktop.Opened.Count > 0);
        Assert.Equal("http://localhost:8080/profile", shown.Desk.Desktop.Opened[^1].ToString());
        shown.Desk.Main.Account.UnlinkCommand.Execute(null);
        shown.Settle();
        Assert.Equal("Desligar este PC?", shown.Desk.Main.Dialog!.Title);
    }

    [AvaloniaFact]
    public async Task Every_card_says_its_name_and_only_the_games_of_this_pc_have_a_sign()
    {
        using var shown = await ShownWindow.OpenAsync("site, library", Whole);

        var names = shown.Visible<Button>().Where(button => button.Classes.Contains("gameCard")).Select(ShownWindow.NameOf).ToList();

        Assert.Equal(9, names.Count);
        Assert.Contains(SiteScreens.Away, names);
        Assert.Contains("Dave the Diver, escolher save", names);
        Assert.Contains("Elden Ring, save recusado", names);
        Assert.DoesNotContain(shown.Visible<Button>(), button => button.Classes.Contains("gear"));
    }

    [AvaloniaFact]
    public async Task A_card_opens_the_page_with_the_keyboard_and_back_returns_the_focus_to_it()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var card = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button) == "Dave the Diver, escolher save");
        card.Focus(NavigationMethod.Tab);

        shown.Press(Key.Enter);
        await TestDesk.Until(() => !shown.Desk.Session.Library.IsReadingGame);
        shown.Settle();

        Assert.True(shown.Desk.Main.Library.ShowsGame);
        Assert.Equal("Voltar à biblioteca", ShownWindow.NameOf(shown.Focused));
        shown.Press(Key.Enter);

        Assert.True(shown.Desk.Main.Library.ShowsCards);
        Assert.Equal("Dave the Diver, escolher save", ShownWindow.NameOf(shown.Focused));
    }

    [AvaloniaFact]
    public async Task The_gear_is_at_the_end_of_the_numbers_of_a_game_of_this_pc_and_opens_its_page_with_the_way_back()
    {
        using var shown = await ShownWindow.OpenAsync("site, game");
        var gear = Assert.Single(shown.Visible<Button>(), button => button.Classes.Contains("gear"));
        Assert.Equal("Definições de Dave the Diver neste PC", ShownWindow.NameOf(gear));
        var cover = Assert.Single(shown.Visible<GameSphere_desktop.Views.Controls.MemoryCard>(), card => card.Width == 200 || card.Width == 150);
        var (button, card) = (shown.PlaceOf(gear), shown.PlaceOf(cover));
        Assert.False(button.Intersects(card), $"{button} on {card}");
        var hours = shown.PlaceOf(shown.Visible<TextBlock>().First(text => text.Text == "Horas" && text.Classes.Contains("label")));
        var xp = shown.PlaceOf(shown.Visible<TextBlock>().First(text => text.Text == "XP ganho"));
        Assert.True(button.Left > xp.Right && Math.Abs(button.Top - hours.Top) < 12, $"{button}, {hours}, {xp}");

        gear.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);

        Assert.True(shown.Desk.Main.Library.ShowsPc);
        Assert.Contains("Voltar à ficha", shown.Visible<Button>().Select(ShownWindow.NameOf));
        Assert.Contains("Escolher o save", shown.Visible<Button>().Select(ShownWindow.NameOf));
    }

    [AvaloniaFact]
    public async Task Before_the_first_search_the_page_offers_it_instead_of_saying_that_the_game_is_not_here()
    {
        using var shown = await ShownWindow.OpenAsync("site, game, not searched");

        Assert.DoesNotContain("Este jogo não está instalado neste PC.", shown.Visible<TextBlock>().Select(text => text.Text));
        Assert.Contains("A app ainda não procurou os teus jogos neste PC.", shown.Visible<TextBlock>().Select(text => text.Text));
        var search = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button) == "Procurar jogos");
        search.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        await TestDesk.Until(() => shown.Desk.State.Settings.HasSearched && shown.Desk.Session.Work == SessionWork.None);
        shown.Settle();

        Assert.DoesNotContain("A app ainda não procurou os teus jogos neste PC.", shown.Visible<TextBlock>().Select(text => text.Text));
    }

    [AvaloniaFact]
    public async Task A_game_that_is_not_in_this_pc_has_no_gear_and_nothing_to_change_but_on_the_site()
    {
        using var shown = await ShownWindow.OpenAsync("site, game, not here");

        var buttons = shown.Visible<Button>().Select(ShownWindow.NameOf).ToList();
        Assert.DoesNotContain(shown.Visible<Button>(), button => button.Classes.Contains("gear"));
        Assert.Contains("Este jogo não está instalado neste PC.", shown.Visible<TextBlock>().Select(text => text.Text));
        Assert.Single(buttons, "Enviar save");
        Assert.Empty(shown.Visible<TextBox>());
    }

    [AvaloniaFact]
    public async Task The_secret_texts_of_steam_stay_hidden()
    {
        // Tall, because the secret ones are the last line and only the lines on the screen are made.
        using var shown = await ShownWindow.OpenAsync("site, game", new Size(1920, 2000));

        var texts = shown.Visible<TextBlock>().Select(text => text.Text).ToList();

        Assert.Contains("Primeiros passos", texts);
        Assert.Contains("mais 1 conquista escondida", texts);
        Assert.Contains("Cada uma só mostra os detalhes quando a obtiveres.", texts);
    }

    [AvaloniaFact]
    public async Task Five_hundred_games_do_not_make_five_hundred_cards()
    {
        using var desk = await SiteScreens.SceneAsync(prepare: site =>
            site.Games.AddRange(Enumerable.Range(10, 491).Select(id => SiteScreens.Game(id, $"Game {id:000}"))));
        Assert.Equal(500, desk.Main.Library.Cards.Count);
        var watch = Stopwatch.StartNew();

        using var shown = new ShownWindow(desk, Whole);

        var opening = watch.Elapsed;
        var made = shown.Window.GetVisualDescendants().OfType<Button>().Count(button => button.Classes.Contains("gameCard"));
        TestContext.Current.TestOutputHelper!.WriteLine($"500 games: window in {opening.TotalMilliseconds:0} ms with {made} cards.");
        Assert.InRange(made, 1, 80);
        watch.Restart();
        desk.Main.Library.Search = "Game 1";
        shown.Settle();
        TestContext.Current.TestOutputHelper!.WriteLine($"search in {watch.Elapsed.TotalMilliseconds:0} ms.");
        Assert.True(opening < TimeSpan.FromSeconds(10), $"{opening}");
    }

    [AvaloniaTheory]
    [InlineData(Language.Portuguese, "Alterados há pouco")]
    [InlineData(Language.English, "Recently changed")]
    public async Task The_order_is_not_cut_in_the_smallest_window(Language language, string order)
    {
        using var shown = await ShownWindow.OpenAsync("site, library", ShownWindow.Smallest, language: language);

        Assert.Contains(order, shown.Visible<TextBlock>().Select(text => text.Text));
        Assert.Empty(shown.CutTexts());
    }

    [AvaloniaFact]
    public async Task A_change_of_the_account_keeps_the_focus_on_the_card()
    {
        using var shown = await ShownWindow.OpenAsync("site, library");
        var card = Assert.Single(shown.Visible<Button>(), button => ShownWindow.NameOf(button) == "Elden Ring, save recusado");
        card.Focus(NavigationMethod.Tab);

        await shown.Desk.Session.Library.RefreshAsync();
        shown.Settle();

        Assert.Same(card, shown.Focused);
    }
}
