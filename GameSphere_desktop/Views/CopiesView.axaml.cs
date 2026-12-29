using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class CopiesView : UserControl
{
    public CopiesView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back);
    }
}
