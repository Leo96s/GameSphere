using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Keyboard order, Escape and where the focus stays in the screens of Minecraft and of the copies.</summary>
[Collection(nameof(TestDesk))]
public sealed class CopyFocusTests
{
    private static Button Named(ShownWindow shown, string name) =>
        shown.Visible<Button>().First(button => ShownWindow.NameOf(button) == name);

    private static void Enter(ShownWindow shown, Button button)
    {
        button.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
        shown.Settle();
        shown.Settle();
    }

    private static void AssertFocused(ShownWindow shown) => Assert.True(
        shown.Focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
        $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");

    [AvaloniaTheory]
    [InlineData("minecraft", new[] { "Voltar à ficha", "Ver cópias de Ilha do Farol" })]
    [InlineData("copies", new[] { "Voltar ao Minecraft", "Abrir a pasta das cópias", "Guardar noutra pasta" })]
    [InlineData("player", new[] { "Responder mais tarde" })]
    [InlineData("big save", new[] { "Ver cópias" })]
    [InlineData("copy settings", new[] { "Espaço máximo", "Cópias de cada mundo", "Mudar a pasta das cópias", "Abrir a pasta das cópias" })]
    public async Task Tab_follows_the_order_of_the_screen(string screen, string[] expected)
    {
        using var shown = await ShownWindow.OpenAsync(screen);

        var reached = shown.TabAround().Select(ShownWindow.NameOf).ToList();

        // From wherever the keyboard started, the order is that of the screen.
        var found = reached.Where(expected.Contains).Distinct().ToList();
        var start = found.IndexOf(expected[0]);
        Assert.Equal(expected, found.Skip(start).Concat(found.Take(start)));
    }

    [AvaloniaFact]
    public async Task Back_from_the_copies_the_keyboard_is_on_the_world_that_opened_them()
    {
        using var shown = await ShownWindow.OpenAsync("minecraft");
        var button = Named(shown, "Ver cópias de Ilha do Farol");

        Enter(shown, button);
        Assert.Equal("Voltar ao Minecraft", ShownWindow.NameOf(shown.Focused));
        shown.Press(Key.Enter);
        shown.Settle();
        shown.Settle();

        Assert.Same(button, shown.Focused);
    }

    [AvaloniaFact]
    public async Task Back_from_the_copies_of_a_big_save_the_keyboard_is_on_the_button_that_opened_them()
    {
        using var shown = await ShownWindow.OpenAsync("big save");
        var button = Named(shown, "Ver cópias");

        Enter(shown, button);
        shown.Press(Key.Enter);
        shown.Settle();
        shown.Settle();

        Assert.Same(button, shown.Focused);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_keyboard_is_not_lost_when_the_question_to_delete_closes(bool accepts)
    {
        using var shown = await ShownWindow.OpenAsync("copies");
        var desk = shown.Desk;
        var trash = shown.Visible<Button>().First(button => ShownWindow.NameOf(button).StartsWith("Apagar a cópia de", StringComparison.Ordinal));

        Enter(shown, trash);
        Assert.True(desk.Main.HasDialog);
        if (accepts)
        {
            await desk.Main.ConfirmDialogCommand.RunAsync();
        }
        else
        {
            shown.Press(Key.Escape);
        }

        shown.Settle();
        shown.Settle();

        Assert.False(desk.Main.HasDialog);
        AssertFocused(shown);
        if (!accepts)
        {
            Assert.Same(trash, shown.Focused);
        }
    }

    [AvaloniaFact]
    public async Task Saving_elsewhere_keeps_the_keyboard_on_the_page()
    {
        using var shown = await ShownWindow.OpenAsync("copies");
        var desk = shown.Desk;
        desk.Desktop.Destination = desk.Data.Folder.FilePath("kept.zip");
        var page = desk.Main.Library.CopiesPage;
        var button = shown.Visible<Button>().First(found => ShownWindow.NameOf(found) == "Guardar noutra pasta");
        desk.CopyDisk.Reset();

        Enter(shown, button);
        AssertFocused(shown);
        desk.CopyDisk.Set();
        await TestDesk.Until(() => !page.IsSaving);
        shown.Settle();
        shown.Settle();

        AssertFocused(shown);
    }

    [AvaloniaFact]
    public async Task The_arrows_and_space_choose_a_player_and_leaving_gives_the_focus_back()
    {
        using var shown = await ShownWindow.OpenAsync("minecraft, asking");
        var open = shown.ButtonOf(TextKey.SayWho);
        Enter(shown, open);
        Assert.Equal("Quem és tu em Vale do Moinho?", AutomationProperties.GetName(shown.Focused!));
        var first = shown.Visible<RadioButton>().First(button => button.Classes.Contains("opt"));
        first.Focus(NavigationMethod.Tab);

        shown.Press(Key.Space);

        var question = shown.Desk.Main.Library.PlayerAsked!;
        Assert.True(question.Options[0].IsPicked);
        Assert.True(shown.ButtonOf(TextKey.ThisIsMe).IsEffectivelyEnabled);
        Enter(shown, shown.ButtonOf(TextKey.AnswerLater));
        Assert.Same(open, shown.Focused);
    }

    [AvaloniaFact]
    public async Task The_keyboard_is_not_lost_when_the_player_is_said()
    {
        using var shown = await ShownWindow.OpenAsync("minecraft, asking");
        Enter(shown, shown.ButtonOf(TextKey.SayWho));
        shown.Desk.Main.Library.PlayerAsked!.Options[0].IsPicked = true;
        shown.Settle();

        Enter(shown, shown.ButtonOf(TextKey.ThisIsMe));
        await TestDesk.Until(() => !shown.Desk.Main.Library.IsAskingPlayer);
        shown.Settle();
        shown.Settle();

        AssertFocused(shown);
    }
}
