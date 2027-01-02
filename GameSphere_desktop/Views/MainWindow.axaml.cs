using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _model;
    private bool _isDiscarded;

    public MainWindow() => InitializeComponent();

    /// <summary>The person closed the window. What happens next is not decided here.</summary>
    public event Action? CloseRequested;

    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>Closes it for good, letting go of the views and of what they hold.</summary>
    public void Discard()
    {
        _isDiscarded = true;
        // Before the model goes, so that the views leave with it and nothing they show is written back.
        Content = null;
        DataContext = null;
        Close();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.DialogFailed -= FocusConfirm;
        }

        _model = DataContext as MainViewModel;
        if (_model is not null)
        {
            _model.DialogFailed += FocusConfirm;
        }
    }

    // The buttons were disabled meanwhile, and the keyboard would start from nowhere.
    private void FocusConfirm() => Dispatcher.UIThread.Post(
        () => this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.Command == _model?.ConfirmDialogCommand && button.IsEffectivelyVisible)
            ?.Focus(NavigationMethod.Tab),
        DispatcherPriority.Loaded);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_isDiscarded && e.CloseReason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown))
        {
            e.Cancel = true;
            CloseRequested?.Invoke();
        }
    }
}
