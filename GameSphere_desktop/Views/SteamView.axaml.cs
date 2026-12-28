using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class SteamView : UserControl
{
    public SteamView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back);
    }
}
