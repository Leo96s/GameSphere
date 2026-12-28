using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Where the keyboard stays with the confirmation of linking Epic.</summary>
[Collection(nameof(TestDesk))]
public sealed class StoreFocusTests
{
    [AvaloniaFact]
    public async Task The_keyboard_stays_in_the_question_when_linking_fails()
    {
        using var shown = await ShownWindow.OpenAsync("stores, not linked");
        var desk = shown.Desk;
        desk.EpicAnswer = () => FakeHandler.Error(500);
        desk.Main.Preferences.LinkEpicCommand.Execute(null);
        shown.Settle();
        var dialog = desk.Main.Dialog!;
        var confirm = Assert.Single(shown.Visible<Button>(), button => button.Content as string == dialog.ConfirmText
            && button.Classes.Contains("primary") && button.Command == desk.Main.ConfirmDialogCommand);
        confirm.Focus(NavigationMethod.Tab);

        shown.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        shown.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await TestDesk.Until(() => desk.Main.Dialog is { HasError: true, IsBusy: false });
        shown.Settle();

        var focused = shown.Focused as Button;
        Assert.True(focused is not null && (focused == confirm || focused.Command == desk.Main.CancelDialogCommand),
            $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");
    }
}
