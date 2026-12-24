using Avalonia;
using Avalonia.Controls;

namespace GameSphere_desktop.Views;

/// <summary>A small window at the corner of the desktop, which never takes the focus.</summary>
public partial class NoticeWindow : Window
{
    private const int Gap = 16;

    public NoticeWindow()
    {
        InitializeComponent();
        Opened += (_, _) => ToCorner();
        SizeChanged += (_, _) => ToCorner();
    }

    private void ToCorner()
    {
        if (Screens.Primary is not { } screen)
        {
            return;
        }

        var area = screen.WorkingArea;
        var size = PixelSize.FromSize(ClientSize, screen.Scaling);
        var gap = (int)(Gap * screen.Scaling);
        Position = new PixelPoint(area.Right - size.Width - gap, area.Bottom - size.Height - gap);
    }
}
