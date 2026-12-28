using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Where the keyboard stays after a question of the page of a game, and after leaving a page.</summary>
[Collection(nameof(TestDesk))]
public sealed class EditFocusTests
{
    [AvaloniaTheory]
    [InlineData("Apagar review", false)]
    [InlineData("Apagar review", true)]
    [InlineData("Remover jogo", true)]
    public async Task The_keyboard_is_not_lost_when_a_question_closes(string name, bool accepts)
    {
        using var shown = await ShownWindow.OpenAsync("edit, no cover");
        var desk = shown.Desk;
        var button = Assert.Single(shown.Visible<Button>(), found => found.Content as string == name);
        button.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        Assert.True(desk.Main.HasDialog);

        if (accepts)
        {
            await desk.Main.ConfirmDialogCommand.RunAsync();
        }
        else
        {
            shown.Press(Key.Escape);
        }

        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        shown.Settle();
        shown.Settle();

        Assert.True(shown.Focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");
    }

    [AvaloniaTheory]
    [InlineData("add", "Voltar à biblioteca")]
    [InlineData("contact", "Voltar à biblioteca")]
    [InlineData("steam games, one of them", "Voltar à ficha")]
    public async Task The_keyboard_is_not_lost_when_a_page_is_left(string screen, string back)
    {
        using var shown = await ShownWindow.OpenAsync(screen);
        var button = Assert.Single(shown.Visible<Button>(), found => found.Content as string == back);
        button.Focus(NavigationMethod.Tab);

        shown.Press(Key.Enter);
        shown.Settle();
        shown.Settle();

        Assert.True(shown.Focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");
    }

    [AvaloniaTheory]
    [InlineData("Ver Steam")]
    [InlineData("Ver os teus PCs")]
    public async Task Back_in_the_preferences_the_keyboard_is_on_the_button_that_left_them(string open)
    {
        using var shown = await ShownWindow.OpenAsync("preferences");
        Assert.Single(shown.Visible<Button>(), found => found.Content as string == open).Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        shown.Settle();
        Assert.Equal("Voltar às definições", ShownWindow.NameOf(shown.Focused));

        shown.Press(Key.Enter);
        shown.Settle();
        shown.Settle();

        Assert.Equal(open, ShownWindow.NameOf(shown.Focused));
    }
}
