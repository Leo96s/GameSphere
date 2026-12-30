using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Startup;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Contract C1, C3, C6 and F6.</summary>
[Collection(nameof(TestDesk))]
public sealed class StartupTests
{
    private static TestDesk Off()
    {
        var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Autostart.State = AutostartState.Off;
        return desk;
    }

    private static async Task<TestDesk> InLibraryAsync(TestDesk desk)
    {
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        return desk;
    }

    [AvaloniaFact]
    public async Task The_question_comes_after_linking_and_the_first_search_and_not_now_is_an_answer()
    {
        using var desk = await InLibraryAsync(Off());
        var question = Assert.IsType<DialogViewModel>(desk.Main.Dialog);
        Assert.Equal(desk.Texts[TextKey.StartAskTitle], question.Title);

        desk.Main.CancelDialogCommand.Execute(null);
        desk.Main.ComeBack();

        Assert.Null(desk.Main.Dialog);
        Assert.True(desk.State.Settings.AutostartAsked);
        Assert.Equal(AutostartState.Off, desk.Autostart.State);
    }

    [AvaloniaFact]
    public async Task Yes_turns_it_on_and_a_refusal_keeps_the_question()
    {
        using var desk = Off();
        desk.Autostart.Refuses = true;
        await InLibraryAsync(desk);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal(desk.Texts[TextKey.StartAskFailed], desk.Main.Dialog!.Error);
        Assert.False(desk.State.Settings.AutostartAsked);

        desk.Autostart.Refuses = false;
        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Null(desk.Main.Dialog);
        Assert.Equal(AutostartState.On, desk.Autostart.State);
        Assert.True(desk.State.Settings.AutostartAsked);
    }

    [AvaloniaFact]
    public async Task It_waits_for_another_question_and_for_the_window()
    {
        using var desk = Off();
        desk.Desktop.IsWindowHidden = true;
        await InLibraryAsync(desk);
        Assert.Null(desk.Main.Dialog);

        desk.Desktop.IsWindowHidden = false;
        desk.Main.ComeBack();

        Assert.NotNull(desk.Main.Dialog);
    }

    [AvaloniaTheory]
    [InlineData(AutostartState.NotInstalled)]
    [InlineData(AutostartState.OtherDataFolder)]
    [InlineData(AutostartState.TurnedOffOutside)]
    [InlineData(AutostartState.On)]
    public async Task Nothing_is_asked_when_it_cannot_or_was_already_decided(AutostartState state)
    {
        using var desk = Off();
        desk.Autostart.State = state;

        await InLibraryAsync(desk);

        Assert.Null(desk.Main.Dialog);
        Assert.Equal(state, desk.Autostart.State);
    }

    [AvaloniaFact]
    public async Task The_preferences_show_what_the_system_says()
    {
        using var desk = await InLibraryAsync(Off());
        desk.Main.CancelDialogCommand.Execute(null);
        var startup = desk.Main.Startup;
        desk.Autostart.State = AutostartState.TurnedOffOutside;
        desk.Main.IsPreferences = true;

        Assert.True(startup.IsOff);
        Assert.True(startup.IsTurnedOffOutside);

        startup.IsOn = true;

        Assert.True(startup.IsOn);
        desk.Autostart.Refuses = true;
        startup.IsOff = true;
        Assert.True(startup.IsOn);
        Assert.Equal(desk.Texts[TextKey.StartStopRefused], startup.Error);
    }
}
