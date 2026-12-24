using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace GameSphere_desktop.Tests.Views;

/// <summary>One screen alone in a window drawn in memory, before the navigation of the app reaches it.</summary>
internal sealed class ShownView : IDisposable
{
    public ShownView(Control view, object model, int width = 1000, int height = 720, ThemeVariant? theme = null)
    {
        view.DataContext = model;
        Window = new Window { Content = view, Width = width, Height = height, RequestedThemeVariant = theme ?? ThemeVariant.Light };
        Window.Show();
        Settle();
    }

    public Window Window { get; }

    public Control? Focused => Window.FocusManager?.GetFocusedElement() as Control;

    public static string NameOf(Control? control) =>
        control is null ? "" : ControlAutomationPeer.CreatePeerForElement(control).GetName() ?? "";

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public IEnumerable<T> Visible<T>()
        where T : Control => Window.GetVisualDescendants().OfType<T>().Where(control => control.IsEffectivelyVisible && control.Bounds.Width > 0);

    public List<string> Texts() =>
        [.. Visible<TextBlock>().Select(text => text.Text ?? text.Inlines?.Text).Where(text => !string.IsNullOrEmpty(text)).Cast<string>()];

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Settle();
    }

    public List<Control> TabAround()
    {
        var reached = new List<Control>();
        for (var i = 0; i < 300; i++)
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

    /// <summary>The texts that do not fit in the width of the window.</summary>
    public List<string> CutTexts()
    {
        var cut = new List<string>();
        foreach (var text in Visible<TextBlock>())
        {
            var words = text.Text ?? text.Inlines?.Text;
            if (string.IsNullOrEmpty(words))
            {
                continue;
            }

            var place = new Rect(text.Bounds.Size).TransformToAABB(text.TransformToVisual(Window)!.Value);
            if (text.TextLayout.Width > text.Bounds.Width + 1 || text.TextLayout.TextLines.Any(line => line.HasCollapsed)
                || place.Left < -0.5 || place.Right > Window.ClientSize.Width + 0.5)
            {
                cut.Add($"'{words}' from {place.Left:0} to {place.Right:0}");
            }
        }

        return cut;
    }

    public void Dispose()
    {
        Window.Close();
        Window.Content = null;
    }
}
