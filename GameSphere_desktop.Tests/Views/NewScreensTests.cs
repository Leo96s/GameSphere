using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The achievements and the validation, drawn in memory at every width and in both themes.</summary>
[Collection(nameof(TestDesk))]
public sealed class NewScreensTests : IDisposable
{
    public void Dispose() => Texts.Shared.Language = Language.Portuguese;

    private static Texts Use(Language language)
    {
        Texts.Shared.Language = language;
        return Texts.Shared;
    }

    public static TheoryData<int, Language, bool> Sizes
    {
        get
        {
            var data = new TheoryData<int, Language, bool>();
            foreach (var width in new[] { 480, 720, 1000, 1920 })
            {
                data.Add(width, Language.Portuguese, false);
                data.Add(width, Language.English, true);
            }

            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public async Task The_achievements_fit(int width, Language language, bool isDark)
    {
        using var desk = await AchievementsTests.StartedAsync(texts: Use(language));
        var model = new GameSphere_desktop.ViewModels.AchievementsViewModel(desk.Session, desk.Texts, () => { });
        using var shown = new ShownView(new AchievementsView(), model, width, 2400, isDark ? ThemeVariant.Dark : ThemeVariant.Light);
        model.General[0].IsOpen = true;
        shown.Settle();

        Assert.Empty(shown.CutTexts());
        Assert.NotEmpty(shown.Visible<MedalView>());
        Assert.NotEmpty(shown.Visible<DifficultyChip>());
        Assert.Contains(Texts.Shared[TextKey.MedalGeneralTitle], shown.Texts());
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public async Task The_validation_fits(int width, Language language, bool isDark)
    {
        using var desk = await ValidateTests.FoundAsync(
            Use(language), "A very long name of a game found in a folder outside the stores, with every expansion", "Two");
        var model = ValidateTests.Screen(desk);
        using var shown = new ShownView(new ValidateView(), model, width, 720, isDark ? ThemeVariant.Dark : ThemeVariant.Light);
        model.PickAllCommand.Execute(null);
        model.Rows[1].Name = "";
        await model.JoinCommand.RunAsync();
        shown.Settle();

        Assert.Empty(shown.CutTexts());
        Assert.Contains(Texts.Shared[TextKey.LooseNameMissing], shown.Texts());
    }

    [AvaloniaTheory]
    [InlineData(Language.Portuguese)]
    [InlineData(Language.English)]
    public async Task The_validation_is_used_with_the_keyboard_and_every_control_has_a_name(Language language)
    {
        using var desk = await ValidateTests.FoundAsync(Use(language), "One", "Two");
        desk.Library.Known("Uno", 5);
        var model = ValidateTests.Screen(desk);
        using var shown = new ShownView(new ValidateView(), model);

        var reached = shown.TabAround();
        Assert.All(reached, control => Assert.NotEmpty(ShownView.NameOf(control)));
        var names = reached.Select(ShownView.NameOf).ToList();
        Assert.Contains(Texts.Shared.With(TextKey.LoosePick, "One"), names);
        Assert.Contains(Texts.Shared.With(TextKey.LooseNameOf, "One"), names);
        Assert.Contains(Texts.Shared.With(TextKey.LooseSeeFolderOf, "Two"), names);

        var pick = shown.Visible<CheckBox>().First();
        pick.Focus(NavigationMethod.Tab);
        shown.Press(Key.Space);
        var box = shown.Visible<TextBox>().First();
        box.Focus(NavigationMethod.Tab);
        box.Text = "Uno";
        var join = shown.Visible<Button>().Single(button => button.Classes.Contains("primary"));
        join.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);

        await TestDesk.Until(() => model.Rows.Count == 1);
        Assert.Equal("Uno", desk.State.Games.Single(game => game.IsValidated).Title);
    }

    [AvaloniaFact]
    public async Task A_refused_name_takes_the_focus_and_a_new_search_keeps_it()
    {
        using var desk = await ValidateTests.FoundAsync(Use(Language.Portuguese), "One");
        var model = ValidateTests.Screen(desk);
        using var shown = new ShownView(new ValidateView(), model);
        model.Rows[0].IsPicked = true;
        var box = shown.Visible<TextBox>().First();
        box.Text = "";

        await model.JoinCommand.RunAsync();
        shown.Settle();
        Assert.Same(box, shown.Focused);
        Assert.Equal(Texts.Shared[TextKey.LooseNameMissing], AutomationProperties.GetHelpText(box));

        box.Text = "Half";
        desk.Finder.Games.Add(TestDesk.Game("Two", store: GameSphere_desktop.Discovery.GameStore.Folder, asks: true));
        await desk.Session.SearchAsync();
        shown.Settle();

        Assert.Same(box, shown.Focused);
        Assert.Equal("Half", box.Text);
    }

    [AvaloniaFact]
    public async Task The_focus_stays_in_the_screen_when_the_rows_go_away()
    {
        using var desk = await ValidateTests.FoundAsync(Use(Language.Portuguese), "One");
        var model = ValidateTests.Screen(desk);
        using var shown = new ShownView(new ValidateView(), model);
        model.Rows[0].IsPicked = true;
        shown.Settle();
        var reject = shown.Visible<Button>().Single(button => button.Content as string == model.RejectText);
        reject.Focus(NavigationMethod.Tab);

        shown.Press(Key.Enter);
        // The rows go away before the answer ends, and only then the focus moves.
        await TestDesk.Until(() =>
        {
            shown.Settle();
            return model.IsEmpty && shown.Focused is not null;
        });

        Assert.Equal(Texts.Shared[TextKey.LooseBack], ShownView.NameOf(shown.Focused));
    }

    [AvaloniaFact]
    public async Task The_question_of_which_game_shows_only_when_there_is_one()
    {
        using var desk = await ValidateTests.FoundAsync(Use(Language.Portuguese), "Tomb Raider");
        desk.Library.Doubtful("Tomb Raider", FakeLibrary.Entry(1, "Tomb Raider", 1996), FakeLibrary.Entry(2, "Tomb Raider", 2013));
        var model = ValidateTests.Screen(desk);
        using var shown = new ShownView(new ValidateView(), model);
        Assert.Empty(shown.Visible<DoubtsView>());
        model.Rows[0].IsPicked = true;

        await model.JoinCommand.RunAsync();
        shown.Settle();

        Assert.Single(shown.Visible<DoubtsView>());
    }

    [AvaloniaFact]
    public async Task The_achievements_are_used_with_the_keyboard()
    {
        using var desk = await AchievementsTests.StartedAsync(texts: Use(Language.Portuguese));
        var model = new GameSphere_desktop.ViewModels.AchievementsViewModel(desk.Session, desk.Texts, () => { });
        using var shown = new ShownView(new AchievementsView(), model);

        var reached = shown.TabAround();

        Assert.All(reached, control => Assert.NotEmpty(ShownView.NameOf(control)));
        var names = reached.Select(ShownView.NameOf).ToList();
        Assert.Contains("Grupo", names);
        Assert.Contains("Ver as 4 metas", names);
        Assert.Contains("Todas 8", names);
        var more = shown.Visible<Avalonia.Controls.Primitives.ToggleButton>().Single(button => ShownView.NameOf(button) == "Ver as 4 metas");
        more.Focus(NavigationMethod.Tab);
        shown.Press(Key.Space);
        Assert.True(model.General[0].IsOpen);
    }

    [AvaloniaFact]
    public void Every_medal_and_difficulty_has_a_drawing_and_a_name()
    {
        using var shown = new ShownView(new WrapPanel(), new object());
        var panel = (WrapPanel)shown.Window.Content!;
        foreach (var id in MedalView.Known.Concat(["actionHours", "brandNew"]))
        {
            for (var tier = 0; tier <= 9; tier++)
            {
                panel.Children.Add(new MedalView { Motif = id, Tier = tier, GoalText = "10 000", Width = 40 });
            }
        }

        foreach (var difficulty in Enum.GetValues<GameSphere_desktop.Sync.AchievementDifficulty>())
        {
            panel.Children.Add(new DifficultyChip { Difficulty = difficulty });
        }

        shown.Settle();
        shown.Window.CaptureRenderedFrame()?.Dispose();
    }
}
