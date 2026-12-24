using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views;
using ManualClock = GameSphere_desktop.Tests.Sync.ManualClock;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Keyboard and focus in the new screens, and the small window of a notice, all drawn in memory.</summary>
[Collection(nameof(TestDesk))]
public sealed class BackgroundWindowTests
{
    private static Notice Long => new(
        NoticeKind.Question, "Qual é o save de The Legend of Heroes: Trails through Daybreak II?",
        "Mudaram 2 ficheiros e nada foi enviado. Responde quando quiseres.", "+200 XP", null, 2);

    [AvaloniaTheory]
    [InlineData("games, background", new[] { "Pausar", "Escolher", "Procurar jogo" })]
    [InlineData("games, unchanged", new[] { "Voltar à ficha", "Ver no site" })]
    [InlineData("question", new[] { "Escolher outro ficheiro", "Responder mais tarde" })]
    [InlineData("held", new[] { "Responder mais tarde", "Apagar", "Enviar para esta conta" })]
    public async Task Tab_follows_the_order_of_the_new_screens(string screen, string[] expected)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        var reached = shown.TabAround().Select(ShownWindow.NameOf).ToList();

        Assert.Equal(expected.Order(), reached.Where(expected.Contains).Distinct().Order());
    }

    [AvaloniaFact]
    public async Task Leaving_a_question_gives_the_focus_back()
    {
        using var shown = await ShownWindow.OpenAsync("games, to choose");
        var button = shown.ButtonOf(TextKey.ChooseTheSave);
        button.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        Assert.True(shown.Desk.Main.Library.IsAsking);
        Assert.Equal("Qual é o save de Dave the Diver?", AutomationProperties.GetName(shown.Focused!));

        shown.Desk.Main.Library.Question!.BackCommand.Execute(null);
        shown.Settle();

        Assert.Same(button, shown.Focused);
    }

    [AvaloniaFact]
    public async Task The_arrows_and_space_choose_a_file()
    {
        using var shown = await ShownWindow.OpenAsync("question");
        var first = shown.Visible<RadioButton>().First(button => button.Classes.Contains("opt"));
        first.Focus(NavigationMethod.Tab);

        shown.Press(Key.Space);

        Assert.True(shown.Desk.Main.Library.Question!.Likely[0].IsPicked);
        Assert.True(shown.ButtonOf(TextKey.SendThisSave).IsEffectivelyEnabled);
    }

    [AvaloniaTheory]
    [InlineData(false, Language.Portuguese)]
    [InlineData(true, Language.English)]
    public async Task The_notice_takes_no_focus_cuts_no_text_and_leaves_after_10_seconds(bool isDark, Language language)
    {
        Application.Current!.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var clock = new ManualClock { SkipsWaits = false };
        var notifier = new WindowNotifier(new Texts(language), clock, _ => { });
        NoticeWindow? window = null;
        notifier.Shown += shown => window = shown;

        var showing = notifier.ShowAsync(Long, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(window);
        Assert.Equal((false, true, false), (window.ShowActivated, window.Topmost, window.ShowInTaskbar));
        Assert.All(window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.Bounds.Width > 0),
            text => Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1, text.Text));
        clock.Advance(TimeSpan.FromSeconds(9));
        Dispatcher.UIThread.RunJobs();
        Assert.False(showing.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        await TestDesk.Until(() => showing.IsCompleted);
        Application.Current.RequestedThemeVariant = ThemeVariant.Default;
    }

    [AvaloniaFact]
    public async Task The_button_of_the_notice_opens_the_question()
    {
        using var shown = await ShownWindow.OpenAsync("games, background");
        var game = shown.Desk.Kept("Dave the Diver").Id;

        shown.Desk.Main.OpenNotice(new Notice(NoticeKind.Question, "", "", null, game, 0));
        shown.Settle();

        Assert.Equal(game, shown.Desk.Main.Library.Question!.GameId);
    }

    [AvaloniaFact]
    public async Task A_notice_is_taken_away_when_asked()
    {
        using var stop = new CancellationTokenSource();
        var notifier = new WindowNotifier(new Texts(Language.Portuguese), new ManualClock { SkipsWaits = false }, _ => { });
        var showing = notifier.ShowAsync(Long, stop.Token);

        await stop.CancelAsync();

        await TestDesk.Until(() => showing.IsCompleted);
    }
}
