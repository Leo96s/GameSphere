using Avalonia.Controls;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class ContactView : UserControl
{
    public ContactView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => DataContext is ContactViewModel { IsSent: true } ? another : back);
    }
}
