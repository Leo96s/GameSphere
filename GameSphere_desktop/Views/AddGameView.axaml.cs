using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class AddGameView : UserControl
{
    public AddGameView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back);
    }
}
