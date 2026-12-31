using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Criteria 98 and 107 and the main window of the plan, in the real window without a screen.</summary>
[Collection(nameof(TestDesk))]
public sealed class MainWindowTests
{
    public static TheoryData<string> AllScreens => [.. Screens.Names];

    public static MatrixTheoryData<string, bool, bool> AllLooks => new(Screens.Names, [false, true], [false, true]);

    [AvaloniaTheory]
    [MemberData(nameof(AllLooks))]
    public async Task Each_screen_is_drawn_with_no_text_cut(string screen, bool isDark, bool isSmall)
    {
        var size = isSmall ? ShownWindow.Smallest : ShownWindow.Usual;
        using var shown = await ShownWindow.OpenAsync(screen, size, isDark ? ThemeVariant.Dark : ThemeVariant.Light);
        Assert.Equal(size, shown.Window.ClientSize);
        var portuguese = shown.CutTexts();
        Assert.NotNull(shown.Window.CaptureRenderedFrame());

        Texts.Shared.Language = Language.English;
        shown.Settle();

        Assert.NotNull(shown.Window.CaptureRenderedFrame());
        Assert.Empty(portuguese.Concat(shown.CutTexts()));
        Assert.DoesNotContain("Session", shown.Desk.Log.Entries.Select(entry => entry.Where));
    }

    [AvaloniaTheory]
    [MemberData(nameof(AllScreens))]
    public async Task Each_button_field_and_line_has_a_name(string screen)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        // The ends of a scroll bar cannot be reached with the keyboard.
        var controls = shown.Visible<Control>().Where(control => control is (Button or TextBox or ListBoxItem) and not RepeatButton);

        Assert.All(controls, control =>
        {
            var name = ShownWindow.NameOf(control);
            Assert.False(string.IsNullOrWhiteSpace(name), $"{control.GetType().Name} has no name.");
            Assert.DoesNotContain("GameSphere_desktop", name);
        });
    }

    [AvaloniaTheory]
    [MemberData(nameof(AllScreens))]
    public async Task No_screen_asks_for_a_password(string screen)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        Assert.All(shown.Visible<TextBox>(), box =>
        {
            Assert.Equal(default, box.PasswordChar);
            Assert.Contains(ShownWindow.NameOf(box), new[]
                {
                    "Nome deste PC", "Endereço do GameSphere", "Procurar jogo", "Horas", "Minutos", "O que achaste", "Título do jogo",
                    "Título", "Data de lançamento (opcional)", "Procurar nos teus jogos da Steam", "Mensagem",
                    // The career totals of Rocket League.
                    "Vitórias", "Golos", "Defesas", "Assistências", "Remates", "MVP",
                });
        });
        Assert.All(shown.Visible<TextBlock>().Select(text => text.Text ?? "").Where(text => text.Contains("palavra-passe")),
            text => Assert.Contains("nunca vê a tua palavra-passe", text));
    }

    [AvaloniaFact]
    public async Task The_name_of_the_pc_stops_at_60_letters()
    {
        using var shown = await ShownWindow.OpenAsync("link");
        var box = Assert.Single(shown.Visible<TextBox>());
        box.Focus();
        box.SelectAll();

        shown.Window.KeyTextInput(new string('a', 80));

        Assert.Equal(new string('a', 60), shown.Desk.Link.PcName);
    }

    [AvaloniaFact]
    public async Task Light_and_dark_are_not_the_same()
    {
        using var shown = await ShownWindow.OpenAsync("library");
        var light = Middle(shown);

        shown.Window.RequestedThemeVariant = ThemeVariant.Dark;
        shown.Settle();

        var dark = Middle(shown);
        Assert.True(light - dark > 100, $"The page went from {light} to {dark}.");
    }

    [AvaloniaFact]
    public async Task Changing_the_language_changes_what_is_on_the_screen()
    {
        using var shown = await ShownWindow.OpenAsync("preferences");
        Assert.Contains("Pastas extra", TextsOf(shown));

        var english = Assert.Single(shown.Visible<RadioButton>(), button => button.Content as string == "English");
        english.IsChecked = true;
        shown.Settle();

        Assert.Contains("Extra folders", TextsOf(shown));
        Assert.DoesNotContain("Pastas extra", TextsOf(shown));
        Assert.Equal("Library", Assert.IsType<string>(shown.Visible<RadioButton>().First().Content));
    }

    [AvaloniaFact]
    public async Task Changing_tabs_does_not_change_the_language()
    {
        using var shown = await ShownWindow.OpenAsync("preferences", language: Language.English);

        shown.Desk.Main.IsLibrary = true;
        shown.Settle();
        shown.Desk.Main.IsPreferences = true;
        shown.Settle();

        Assert.Equal(Language.English, Texts.Shared.Language);
    }

    [AvaloniaFact]
    public async Task What_was_picked_is_still_marked_after_scrolling_other_tabs_and_languages()
    {
        Texts.Shared.Language = Language.Portuguese;
        var desk = new TestDesk(texts: Texts.Shared);
        for (var i = 0; i < 30; i++)
        {
            desk.WithTwoNamed($"Prey {i:00}", 2017, 2006);
        }

        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.Main.Library.ConfirmCommand.Execute(null);
        using var shown = new ShownWindow(desk);
        for (var i = 0; i < 30; i++)
        {
            desk.Doubts.Items[i].Options[i % 4].IsPicked = true;
        }

        var scroll = shown.Visible<ScrollViewer>().First(viewer => viewer.Extent.Height > viewer.Viewport.Height + 100);
        foreach (var place in new[] { 0.3, 0.7, 1, 0.5, 0 })
        {
            scroll.Offset = new Vector(0, place * (scroll.Extent.Height - scroll.Viewport.Height));
            shown.Settle();
        }

        desk.Main.IsPreferences = true;
        shown.Settle();
        Texts.Shared.Language = Language.English;
        shown.Settle();
        desk.Main.IsLibrary = true;
        shown.Settle();

        Assert.Equal(Enumerable.Range(0, 30).Select(i => i % 4), desk.Doubts.Items.Select(item => item.Options.ToList().IndexOf(item.Picked!)));
        var marked = shown.Visible<RadioButton>().Where(button => button.DataContext is DoubtOption).ToList();
        Assert.NotEmpty(marked);
        Assert.All(marked, button => Assert.Equal(((DoubtOption)button.DataContext!).IsPicked, button.IsChecked));
    }

    [AvaloniaTheory]
    [InlineData("link", new[] { "Português", "Nome deste PC", "Mudar", "Abrir o site e ligar" })]
    [InlineData("link, address", new[] { "Português", "Nome deste PC", "Endereço do GameSphere", "Guardar", "Cancelar", "Abrir o site e ligar" })]
    [InlineData("code", new[] { "Abrir outra vez", "Copiar código", "Cancelar" })]
    [InlineData("linked", new[] { "Procurar jogos", "Agora não" })]
    [InlineData("no connection", new[] { "Mudar", "Tentar de novo", "Voltar" })]
    [InlineData("nothing found", new[] { "Escolher pasta", "Procurar outra vez", "Continuar sem jogos" })]
    [InlineData("result", new[] { "Escolher o primeiro em todos", "4 programas ficaram de fora", "Procurar noutra pasta", "Abrir a app" })]
    [InlineData("library", new[] { "Biblioteca", "Pausar", "Procurar jogo" })]
    [InlineData("library, to confirm", new[] { "Voltar à biblioteca", "Confirmar" })]
    [InlineData("preferences", new[] { "Definições", "Português", "Procurar outra vez", "Juntar pasta", "Voltar a escolher Skipped", "Desligar este PC" })]
    public async Task Tab_follows_the_order_of_the_screen(string screen, string[] expected)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        var reached = shown.TabAround().Select(ShownWindow.NameOf).ToList();

        Assert.Equal(expected, reached.Where(expected.Contains).Distinct());
    }

    [AvaloniaTheory]
    [MemberData(nameof(AllScreens))]
    public async Task Tab_reaches_every_button_and_field(string screen)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        var reached = shown.TabAround();

        // Inside a choice the arrows go from one option to the next.
        var missing = shown.Visible<Control>()
            .Where(control => control is Button or TextBox && control is not RadioButton && control.TemplatedParent is null && control.IsEffectivelyEnabled)
            .Except(reached).Select(ShownWindow.NameOf);
        Assert.Empty(missing);
        Assert.All(reached, control => Assert.True(control.IsEffectivelyEnabled && control.IsEffectivelyVisible));
    }

    [AvaloniaFact]
    public async Task The_focus_is_drawn()
    {
        using var shown = await ShownWindow.OpenAsync("linked");
        var before = Pixels(shown);

        shown.Press(Key.Tab);

        Assert.Equal("Procurar jogos", ShownWindow.NameOf(shown.Focused));
        Assert.NotEqual(before, Pixels(shown));
    }

    [AvaloniaFact]
    public async Task Enter_in_the_name_links()
    {
        using var shown = await ShownWindow.OpenAsync("link");
        Assert.Single(shown.Visible<TextBox>()).Focus();

        shown.Press(Key.Enter);
        await TestDesk.Until(() => shown.Desk.Link.Step == LinkStep.Linked);

        Assert.Equal(["Sala"], shown.Desk.Server.PcNames);
    }

    [AvaloniaFact]
    public async Task Enter_keeps_the_address_and_escape_leaves_it()
    {
        using var shown = await ShownWindow.OpenAsync("link, address");
        var box = Assert.Single(shown.Visible<TextBox>(), box => ShownWindow.NameOf(box) == "Endereço do GameSphere");
        box.Focus();
        box.Text = "https://other.example.com";
        shown.Press(Key.Escape);
        Assert.False(shown.Desk.Link.IsEditingAddress);
        Assert.Equal("http://localhost:8080", shown.Desk.Link.Address);

        shown.Desk.Link.EditAddressCommand.Execute(null);
        shown.Settle();
        Assert.Equal("http://localhost:8080", box.Text);
        box.Focus();
        box.Text = "https://games.example.com";
        shown.Press(Key.Enter);
        await TestDesk.Until(() => !shown.Desk.Link.IsEditingAddress);
        Assert.Equal("https://games.example.com", shown.Desk.Link.Address);
    }

    [AvaloniaFact]
    public async Task The_question_keeps_the_focus_and_escape_refuses()
    {
        using var shown = await ShownWindow.OpenAsync("unlink question");
        Assert.Equal("Cancelar", ShownWindow.NameOf(shown.Focused));
        Assert.Equal(["Cancelar", "Desligar"], shown.TabAround().Select(ShownWindow.NameOf).Order(StringComparer.Ordinal));

        shown.Press(Key.Escape);

        Assert.False(shown.Desk.Main.HasDialog);
        Assert.Equal(0, shown.Desk.Server.Unlinks);
    }

    [AvaloniaFact]
    public async Task Enter_does_the_focused_button_of_the_question()
    {
        using var shown = await ShownWindow.OpenAsync("unlink question");
        shown.Press(Key.Enter);
        Assert.False(shown.Desk.Main.HasDialog);
        Assert.Equal(0, shown.Desk.Server.Unlinks);

        shown.Desk.Main.Preferences.UnlinkCommand.Execute(null);
        shown.Settle();
        shown.Press(Key.Tab);
        Assert.Equal("Desligar", ShownWindow.NameOf(shown.Focused));
        shown.Press(Key.Enter);
        await TestDesk.Until(() => shown.Desk.Main.Screen == shown.Desk.Link);

        Assert.Equal(1, shown.Desk.Server.Unlinks);
    }

    [AvaloniaFact]
    public async Task Closing_keeps_the_app_open_and_explains_the_tray_only_once()
    {
        using var shown = await ShownWindow.OpenAsync("library");

        shown.Window.Close();
        shown.Settle();
        Assert.True(shown.Window.IsVisible);
        Assert.Contains("A app continua na bandeja", TextsOf(shown));
        Assert.Equal("Entendi", ShownWindow.NameOf(shown.Focused));
        shown.Press(Key.Enter);
        await TestDesk.Until(() => shown.Desk.State.Settings.TrayNoticeShown);
        Assert.Equal(1, shown.Desk.Desktop.Hidden);

        shown.Window.Close();
        shown.Settle();
        Assert.False(shown.Desk.Main.HasDialog);
        Assert.Equal(2, shown.Desk.Desktop.Hidden);
    }

    [AvaloniaFact]
    public async Task The_tray_notice_that_was_seen_does_not_come_back_after_escape()
    {
        using var shown = await ShownWindow.OpenAsync("tray notice");

        shown.Press(Key.Escape);
        shown.Window.Close();
        shown.Settle();

        Assert.False(shown.Desk.Main.HasDialog);
    }

    [AvaloniaFact]
    public async Task The_tray_notice_goes_away_when_the_window_is_closed_again()
    {
        using var shown = await ShownWindow.OpenAsync("tray notice");

        shown.Window.Close();
        shown.Settle();

        Assert.False(shown.Desk.Main.HasDialog);
        Assert.Equal(1, shown.Desk.Desktop.Hidden);
    }

    [AvaloniaFact]
    public async Task A_key_that_cannot_be_read_can_be_replaced_by_linking_again()
    {
        using var shown = await ShownWindow.OpenAsync("key unreadable");
        var again = Assert.Single(shown.Visible<Button>(), button => button.Content as string == "Ligar outra vez");

        again.Command!.Execute(null);
        shown.Settle();

        Assert.Equal(LinkStep.Start, shown.Desk.Link.Step);
        Assert.False(shown.Desk.Link.IsLost);
        Assert.Equal(0, shown.Desk.Server.ForgottenKeys);
        await shown.Desk.Link.LinkCommand.RunAsync();
        Assert.Equal(LinkStep.Linked, shown.Desk.Link.Step);
    }

    [AvaloniaFact]
    public async Task Closing_without_a_tray_minimises()
    {
        using var shown = await ShownWindow.OpenAsync("library");
        shown.HasTray = false;

        shown.Window.Close();
        shown.Settle();

        Assert.True(shown.Window.IsVisible);
        Assert.Equal((0, 1), (shown.Desk.Desktop.Hidden, shown.Desk.Desktop.Minimised));
        Assert.False(shown.Desk.Main.HasDialog);
    }

    [AvaloniaFact]
    public async Task Opening_again_shows_a_hidden_or_minimised_window()
    {
        using var shown = await ShownWindow.OpenAsync("library");
        shown.Window.Hide();
        shown.Window.BringToFront();
        Assert.True(shown.Window.IsVisible);

        shown.Window.WindowState = WindowState.Minimized;
        shown.Window.BringToFront();

        Assert.Equal(WindowState.Normal, shown.Window.WindowState);
        Assert.Contains("Hades", TextsOf(shown));
    }

    [AvaloniaFact]
    public async Task The_window_has_the_smallest_size_of_the_plan()
    {
        using var shown = await ShownWindow.OpenAsync("library");

        Assert.Equal((480, 560), (shown.Window.MinWidth, shown.Window.MinHeight));
    }

    [AvaloniaFact]
    public void When_the_data_cannot_be_opened_the_person_can_try_again()
    {
        Texts.Shared.Language = Language.Portuguese;
        var window = new StartFailedWindow("/pc/home/GameSphere");
        var (retried, quitted) = (0, 0);
        window.Retried += () => retried++;
        window.Quitted += () => quitted++;
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains("Não conseguimos abrir os dados da app", texts);
        Assert.Contains(texts, text => text?.Contains("/pc/home/GameSphere") == true && text.Contains("Não mudámos nada"));
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.Equal((1, 0), (retried, quitted));
        window.Close();
        Assert.Equal((1, 0), (retried, quitted));
    }

    private static List<string> TextsOf(ShownWindow shown) => [.. shown.Visible<TextBlock>().Select(text => text.Text ?? "")];

    private static byte[] Pixels(ShownWindow shown)
    {
        using var frame = shown.Window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
        return bytes;
    }

    private static double Middle(ShownWindow shown) => Pixels(shown).Average(value => (double)value);
}
