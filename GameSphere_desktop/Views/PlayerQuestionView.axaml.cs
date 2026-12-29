using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class PlayerQuestionView : UserControl
{
    public PlayerQuestionView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => later);
    }
}
