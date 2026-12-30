using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The real window, drawn in memory, with everything around it false.</summary>
internal sealed class ShownWindow : IDisposable
{
    public static readonly Size Smallest = new(480, 560);
    public static readonly Size Usual = new(1000, 720);

    public ShownWindow(TestDesk desk, Size? size = null, ThemeVariant? theme = null)
    {
        Desk = desk;
        Window = new MainWindow { DataContext = desk.Main, RequestedThemeVariant = theme ?? ThemeVariant.Light };
        (Window.Width, Window.Height) = size ?? Usual;
        Window.CloseRequested += () => desk.Main.CloseWindow(HasTray);
        Window.Show();
        Settle();
    }

    public TestDesk Desk { get; }

    public MainWindow Window { get; }

    public bool HasTray { get; set; } = true;

    public Control? Focused => Window.FocusManager?.GetFocusedElement() as Control;

    /// <summary>What a screen reader says of a control.</summary>
    public static string NameOf(Control? control) =>
        control is null ? "" : ControlAutomationPeer.CreatePeerForElement(control).GetName() ?? "";

    public static async Task<ShownWindow> OpenAsync(
        string screen, Size? size = null, ThemeVariant? theme = null, Language language = Language.Portuguese)
    {
        Texts.Shared.Language = language;
        return new ShownWindow(await Screens.OpenAsync(screen), size, theme);
    }

    /// <summary>Lets the layout and the focus catch up.</summary>
    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public IEnumerable<T> Visible<T>()
        where T : Control => Window.GetVisualDescendants().OfType<T>().Where(control => control.IsEffectivelyVisible && control.Bounds.Width > 0);

    /// <summary>Where a control is in the window.</summary>
    public Rect PlaceOf(Visual control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Window)!.Value);

    public Button ButtonOf(TextKey text) => Assert.Single(Visible<Button>(), button => button.Content as string == Texts.Shared[text]);

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Settle();
    }

    /// <summary>Everything that Tab reaches, in order, until it starts again.</summary>
    public List<Control> TabAround()
    {
        var reached = new List<Control>();
        for (var i = 0; i < 200; i++)
        {
            Press(Key.Tab);
            if (Focused is not { } control || reached.Contains(control))
            {
                return reached;
            }

            reached.Add(control);
        }

        throw new InvalidOperationException("Tab never comes back.");
    }

    /// <summary>The texts that do not fit in the width they have.</summary>
    public List<string> CutTexts()
    {
        var cut = new List<string>();
        // The text drawn over the art of a card is a decoration: the whole title is written below it or next to it.
        foreach (var text in Visible<TextBlock>().Where(text => !text.Classes.Contains("cardTitle") && !text.Classes.Contains("onCard")))
        {
            var words = text.Text ?? text.Inlines?.Text;
            if (string.IsNullOrEmpty(words))
            {
                continue;
            }

            var layout = text.TextLayout;
            var place = PlaceOf(text);
            if (layout.Width > text.Bounds.Width + 1)
            {
                cut.Add($"'{words}' is {layout.Width:0} wide in {text.Bounds.Width:0}");
            }
            // A title may stop at a number of lines on purpose, but never for lack of width before that.
            else if (layout.TextLines.Any(line => line.HasCollapsed) && (text.MaxLines == 0 || layout.TextLines.Count < text.MaxLines))
            {
                cut.Add($"'{words}' ends in an ellipsis");
            }
            else if (place.Left < -0.5 || place.Right > Window.ClientSize.Width + 0.5)
            {
                cut.Add($"'{words}' goes from {place.Left:0} to {place.Right:0} in a window of {Window.ClientSize.Width:0}");
            }
            else if (text.GetVisualAncestors().OfType<Control>().Where(parent => parent.ClipToBounds || parent is Button).Select(PlaceOf)
                .Any(clip => place.Left < clip.Left - 0.5 || place.Right > clip.Right + 0.5))
            {
                cut.Add($"'{words}' is outside its box");
            }
        }

        return cut;
    }

    public void Dispose()
    {
        // Closing would only hide it, as for a person.
        Window.Hide();
        Window.DataContext = null;
        // Hidden only, each window would keep its surfaces until the end of the run.
        Window.PlatformImpl?.Dispose();
        Desk.Dispose();
        Texts.Shared.Language = Language.Portuguese;
    }
}
