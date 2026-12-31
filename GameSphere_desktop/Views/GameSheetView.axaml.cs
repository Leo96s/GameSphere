using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class GameSheetView : UserControl
{
    // What had the keyboard, to give it back after a question, or to give it to something else when it is disabled.
    private Control? _last;

    public GameSheetView()
    {
        InitializeComponent();
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { DataContext: AchievementShowAll showAll })
            {
                FocusBrought(showAll.NextId);
            }
        });
        AddHandler(GotFocusEvent, (_, e) => _last = e.Source as Control, RoutingStrategies.Bubble);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEffectivelyEnabledProperty && IsEffectivelyEnabled)
            {
                KeepFocus();
            }
        };
        // Only when what had it can no longer have it: a click on the page must not move the page back.
        AddHandler(
            LostFocusEvent,
            (_, e) =>
            {
                if (e.Source is Control { IsEffectivelyEnabled: false } or Control { IsEffectivelyVisible: false })
                {
                    KeepFocus();
                }
            },
            RoutingStrategies.Bubble);
    }

    // The button goes away, so the focus goes to the first line that it brought.
    private void FocusBrought(int id) => Dispatcher.UIThread.Post(
        () => this.GetVisualDescendants().OfType<AchievementRowView>()
            .FirstOrDefault(line => line.DataContext is AchievementRow row && row.Id == id && line.IsEffectivelyVisible)
            ?.FindControl<Border>("row")?.Focus(NavigationMethod.Tab),
        DispatcherPriority.Loaded);

    // After the layout, when it is known where the keyboard went.
    private void KeepFocus() => Dispatcher.UIThread.Post(
        () =>
        {
            if (_last is null || !IsEffectivelyVisible || !IsEffectivelyEnabled
                || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control { IsEffectivelyEnabled: true, IsEffectivelyVisible: true })
            {
                return;
            }

            var next = _last is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && _last.IsAttachedToVisualTree()
                ? _last
                : this.GetVisualDescendants().OfType<RadioButton>()
                    .FirstOrDefault(tab => tab.GroupName == "game" && tab.IsChecked == true && tab.IsEffectivelyVisible);
            next?.Focus(NavigationMethod.Tab);
        },
        DispatcherPriority.Loaded);
}
