using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class SteamGamesView : UserControl
{
    public SteamGamesView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back);
    }
}
