using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class PreferencesView : UserControl
{
    public PreferencesView()
    {
        InitializeComponent();
        // Back from a page of the preferences, the keyboard goes to the button that opened it.
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(
            () =>
            {
                if (DataContext is not PreferencesViewModel { Left: { } left } model)
                {
                    return;
                }

                model.Left = null;
                (left == "steam" ? steamPage : pcsPage).Focus(NavigationMethod.Tab);
            },
            DispatcherPriority.Loaded);
    }
}
