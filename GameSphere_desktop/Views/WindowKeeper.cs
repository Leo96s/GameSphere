using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

/// <summary>
/// The window of the app, made only when it is needed and let go when it is closed, with its images. Everything that the
/// person sees stays in the view models, so the next one shows the same. Only in the thread of the window.
/// </summary>
/// <param name="main">Asked for when a window is made: the model needs the desktop, which needs this.</param>
/// <param name="hasTray">Asked when the person closes the window.</param>
public sealed class WindowKeeper(Func<MainViewModel> main, Func<Task<bool>> hasTray)
{
    // How the last window was, for the next one. Only while the app runs.
    private (Size Size, PixelPoint Position)? _bounds;
    private WindowState _state;
    private (object? Screen, Vector[] Offsets) _scroll = (null, []);

    /// <summary>Null while there is none.</summary>
    public MainWindow? Window { get; private set; }

    public event Action<MainWindow>? Made;

    /// <summary>The window is gone.</summary>
    public event Action? Released;

    /// <summary>Puts it in front of the person.</summary>
    public void Show() => Open().BringToFront();

    /// <summary>For a desktop without a tray, where the app could not be reached. Not over a window that is shown.</summary>
    public void ShowMinimised()
    {
        var window = Open();
        if (!window.IsVisible)
        {
            window.WindowState = WindowState.Minimized;
            window.Show();
        }
    }

    public void Release()
    {
        if (Window is not { } window)
        {
            return;
        }

        Remember(window);
        Window = null;
        window.Discard();
        Released?.Invoke();
    }

    private MainWindow Open()
    {
        if (Window is { } made)
        {
            return made;
        }

        var model = main();
        var window = new MainWindow { DataContext = model };
        Restore(window, model);
        window.Resized += (_, _) => RememberBounds(window);
        window.PositionChanged += (_, _) => RememberBounds(window);
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.Window.WindowStateProperty && window.WindowState != WindowState.Minimized)
            {
                _state = window.WindowState;
            }
        };
        window.CloseRequested += async () => model.CloseWindow(await hasTray());
        window.Activated += (_, _) => model.ComeBack();
        Window = window;
        Made?.Invoke(window);
        return window;
    }

    // A maximised or minimised window keeps the place it had before.
    private void RememberBounds(MainWindow window)
    {
        if (window == Window && window.IsVisible && window.WindowState == WindowState.Normal)
        {
            _bounds = (window.ClientSize, window.Position);
        }
    }

    private void Remember(MainWindow window)
    {
        RememberBounds(window);
        _scroll = ((window.DataContext as MainViewModel)?.Screen, [.. Scrolls(window).Select(viewer => viewer.Offset)]);
    }

    private void Restore(MainWindow window, MainViewModel model)
    {
        if (_bounds is { } bounds)
        {
            (window.Width, window.Height) = (bounds.Size.Width, bounds.Size.Height);
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = bounds.Position;
        }

        window.WindowState = _state;
        var (screen, offsets) = _scroll;
        if (screen != model.Screen || offsets.All(offset => offset == default))
        {
            return;
        }

        // Only once there is something to scroll.
        void Scroll(object? sender, EventArgs args)
        {
            ScrollViewer[] viewers = [.. Scrolls(window)];
            if (viewers.Length < offsets.Length || viewers.Any(viewer => viewer.Viewport == default))
            {
                return;
            }

            window.LayoutUpdated -= Scroll;
            if (model.Screen == screen)
            {
                foreach (var (viewer, offset) in viewers.Zip(offsets))
                {
                    viewer.Offset = offset;
                }
            }
        }

        window.LayoutUpdated += Scroll;
    }

    private static IEnumerable<ScrollViewer> Scrolls(MainWindow window) =>
        window.GetVisualDescendants().OfType<ScrollViewer>().Where(viewer => viewer.IsEffectivelyVisible);
}
