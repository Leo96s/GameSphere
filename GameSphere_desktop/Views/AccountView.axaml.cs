using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace GameSphere_desktop.Views;

public partial class AccountView : UserControl
{
    public AccountView() => InitializeComponent();

    // The command runs after the click, and a menu that is already closed has lost it.
    private void OnChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => open.Flyout?.Hide());
}
