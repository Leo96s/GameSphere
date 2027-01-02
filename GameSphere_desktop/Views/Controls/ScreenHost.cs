using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views.Controls;

/// <summary>
/// Shows the screen of the window. The views of the library and of the achievements are kept when another one is shown:
/// making them again, and decoding their images, takes long enough to be seen.
/// </summary>
public sealed class ScreenHost : Panel
{
    public static readonly StyledProperty<object?> ScreenProperty = AvaloniaProperty.Register<ScreenHost, object?>(nameof(Screen));

    private readonly Dictionary<object, Control> _kept = [];
    private Control? _passing;

    public object? Screen
    {
        get => GetValue(ScreenProperty);
        set => SetValue(ScreenProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ScreenProperty)
        {
            Show();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Show();
    }

    private void Show()
    {
        var screen = Screen;
        // The window has nothing to show any more: what was kept goes with it.
        if (screen is null)
        {
            Control[] views = [.. Children];
            Children.Clear();
            _kept.Clear();
            _passing = null;
            foreach (var left in views)
            {
                // So that it stops listening to its view model, which would hold it and the window.
                left.DataContext = null;
            }

            return;
        }

        var shown = _kept.GetValueOrDefault(screen);
        if (shown is null && _passing is { } passing && passing.DataContext == screen)
        {
            return;
        }

        if (_passing is not null)
        {
            Children.Remove(_passing);
            // So that it stops listening to its view model.
            _passing.DataContext = null;
            _passing = null;
        }

        // The templates are in the window, which is only found once this is in it.
        if (shown is null && this.FindDataTemplate(screen)?.Build(screen) is { } view)
        {
            view.DataContext = screen;
            Children.Add(view);
            if (screen is LibraryViewModel or AchievementsViewModel)
            {
                _kept[screen] = view;
            }
            else
            {
                _passing = view;
            }

            shown = view;
        }

        foreach (var kept in _kept.Values)
        {
            kept.IsVisible = kept == shown;
        }
    }
}
