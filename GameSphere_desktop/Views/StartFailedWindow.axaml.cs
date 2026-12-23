using Avalonia.Controls;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.Views;

/// <summary>Without its data the app cannot start, and writing over it would lose the choices of the person.</summary>
public partial class StartFailedWindow : Window
{
    private bool _isRetrying;

    public StartFailedWindow()
        : this(string.Empty)
    {
    }

    public StartFailedWindow(string folder)
    {
        InitializeComponent();
        Body.Text = Texts.Shared.With(TextKey.StartFailedBody, folder);
        Quit.Click += (_, _) => Close();
        Retry.Click += (_, _) =>
        {
            _isRetrying = true;
            Retried?.Invoke();
        };
        Closed += (_, _) =>
        {
            if (!_isRetrying)
            {
                Quitted?.Invoke();
            }
        };
    }

    public event Action? Retried;

    public event Action? Quitted;
}
