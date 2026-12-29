using Avalonia.Controls;

namespace GameSphere_desktop.Views;

public partial class MinecraftView : UserControl
{
    public MinecraftView()
    {
        InitializeComponent();
        PageFocus.Keep(this, () => back.IsVisible ? back : backToLibrary);
    }
}
