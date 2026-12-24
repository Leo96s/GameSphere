using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class LibraryView : UserControl
{
    private LibraryViewModel? _model;
    // Where the focus was in the list, to give it back when another screen closes.
    private Control? _last;
    private Control? _shown;

    public LibraryView()
    {
        InitializeComponent();
        list.AddHandler(GotFocusEvent, (_, e) => _last = e.Source as Control, RoutingStrategies.Bubble);
        DataContextChanged += (_, _) => Follow();
    }

    private void Follow()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnChanged;
        }

        _model = DataContext as LibraryViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnChanged;
            _shown = Sub();
        }
    }

    private Control? Sub() => _model is { IsAsking: true } ? asking : _model is { ShowsHeld: true } ? held : null;

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        var sub = Sub();
        var isNewQuestion = e.PropertyName == nameof(LibraryViewModel.Question) && sub == asking;
        if (sub == _shown && !isNewQuestion)
        {
            return;
        }

        _shown = sub;
        // After the layout, so that what takes the focus is already there.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_shown == sub)
                {
                    (sub ?? Before())?.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Loaded);
    }

    private Control? Before() => _last is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } last && last.IsAttachedToVisualTree()
        ? last
        : games.SelectedIndex >= 0 ? games.ContainerFromIndex(games.SelectedIndex) : null;
}
