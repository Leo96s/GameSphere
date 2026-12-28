using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class PcsView : UserControl
{
    public PcsView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back);
    }
}
