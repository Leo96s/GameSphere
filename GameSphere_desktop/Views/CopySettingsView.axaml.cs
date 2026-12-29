using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class CopySettingsView : UserControl
{
    public CopySettingsView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => change);
    }
}
