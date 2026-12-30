using Avalonia.Controls;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class UpdateNoteView : UserControl
{
    public UpdateNoteView()
    {
        InitializeComponent();
        // "The app was updated" only counts as told once it was on the screen.
        LayoutUpdated += (_, _) =>
        {
            if (DataContext is UpdateViewModel { IsNoteDone: true } updates && IsEffectivelyVisible)
            {
                updates.DoneShown();
            }
        };
    }
}
