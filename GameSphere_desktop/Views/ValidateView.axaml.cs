using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class ValidateView : UserControl
{
    private ValidateViewModel? _model;

    public ValidateView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.NameRefused -= FocusName;
            _model.Answered -= KeepFocus;
        }

        _model = DataContext as ValidateViewModel;
        if (_model is not null)
        {
            _model.NameRefused += FocusName;
            _model.Answered += KeepFocus;
        }
    }

    // After the button that was used is enabled again.
    private void FocusName(LooseRow row) => Dispatcher.UIThread.Post(
        () => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(box => box.DataContext == row)?.Focus(NavigationMethod.Tab),
        DispatcherPriority.Loaded);

    // The button that was used can be gone or disabled, and the keyboard would start from nowhere.
    private void KeepFocus() => Dispatcher.UIThread.Post(
        () =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Control { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
            {
                this.FindControl<Button>("back")?.Focus(NavigationMethod.Tab);
            }
        },
        DispatcherPriority.Loaded);
}
