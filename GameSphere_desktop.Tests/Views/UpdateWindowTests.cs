using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Contract F1, F2 and F6, in the real window.</summary>
[Collection(nameof(TestDesk))]
public sealed class UpdateWindowTests
{
    [AvaloniaFact]
    public async Task Escape_in_the_question_is_not_now()
    {
        using var shown = await ShownWindow.OpenAsync("startup question");

        shown.Press(Key.Escape);

        Assert.Null(shown.Desk.Main.Dialog);
        Assert.True(shown.Desk.State.Settings.AutostartAsked);
        Assert.Equal(AutostartState.Off, shown.Desk.Autostart.State);
    }

    [AvaloniaFact]
    public async Task The_updated_note_counts_as_seen_only_once_it_is_on_the_screen()
    {
        Texts.Shared.Language = Language.Portuguese;
        var desk = await Screens.OpenAsync("note, updated");
        Assert.Equal("0.1.0", desk.State.Settings.KnownVersion);

        using var shown = new ShownWindow(desk);

        await TestDesk.Until(() => desk.State.Settings.KnownVersion == "0.2.0");
        Assert.True(desk.Main.Updates.IsNoteDone);
    }

    [AvaloniaTheory]
    [InlineData("link, new version", TextKey.UpdateAction)]
    [InlineData("link, download failed", TextKey.TryAgain)]
    public async Task The_screen_that_links_the_pc_shows_the_note_of_the_version(string screen, TextKey button)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        Assert.NotNull(shown.ButtonOf(button));
    }

    [AvaloniaFact]
    public async Task The_preferences_keep_the_order_of_the_plan()
    {
        using var shown = await ShownWindow.OpenAsync("preferences");
        var titles = new[] { TextKey.NoticesTitle, TextKey.StartTitle, TextKey.FullCopies, TextKey.Address, TextKey.UpdateTitle }
            .Select(key => shown.Visible<TextBlock>().First(text => text.Text == Texts.Shared[key] && text.Classes.Contains("h3")))
            .Select(text => shown.PlaceOf(text).Top)
            .ToList();

        Assert.Equal(titles.Order(), titles);
        var unlink = shown.Visible<TextBlock>().First(text => text.Text == Texts.Shared[TextKey.Unlink] && text.Classes.Contains("h3"));
        Assert.True(titles[^1] < shown.PlaceOf(unlink).Top);
    }
}
