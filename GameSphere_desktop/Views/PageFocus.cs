using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace GameSphere_desktop.Views;

/// <summary>Keeps the keyboard on a page whose parts appear, go away and are disabled while it works.</summary>
internal static class PageFocus
{
    /// <param name="fallback">What takes the focus when what had it is gone.</param>
    public static void Keep(UserControl page, Func<Control?> fallback)
    {
        Control? last = null;
        INotifyPropertyChanged? model = null;
        page.AddHandler(InputElement.GotFocusEvent, (_, e) => last = e.Source as Control, RoutingStrategies.Bubble);
        page.AddHandler(
            InputElement.LostFocusEvent,
            (_, e) =>
            {
                if (e.Source is Control { IsEffectivelyEnabled: false } or Control { IsEffectivelyVisible: false })
                {
                    Restore();
                }
            },
            RoutingStrategies.Bubble);
        page.PropertyChanged += (_, e) =>
        {
            if (e.Property == InputElement.IsEffectivelyEnabledProperty && page.IsEffectivelyEnabled)
            {
                Restore();
            }
        };
        page.DataContextChanged += (_, _) => Follow(page.DataContext as INotifyPropertyChanged);
        page.DetachedFromVisualTree += (_, _) => Follow(null);
        page.AttachedToVisualTree += (_, _) => Follow(page.DataContext as INotifyPropertyChanged);

        void Follow(INotifyPropertyChanged? found)
        {
            if (model is not null)
            {
                model.PropertyChanged -= OnChanged;
            }

            model = found;
            if (model is not null)
            {
                model.PropertyChanged += OnChanged;
            }
        }

        void OnChanged(object? sender, PropertyChangedEventArgs e) => Restore();

        // After the layout, when it is known where the keyboard went.
        void Restore() => Dispatcher.UIThread.Post(
            () =>
            {
                if (last is null || !page.IsAttachedToVisualTree() || !page.IsEffectivelyVisible || !page.IsEffectivelyEnabled
                    || TopLevel.GetTopLevel(page)?.FocusManager?.GetFocusedElement()
                        is Control { IsEffectivelyEnabled: true, IsEffectivelyVisible: true })
                {
                    return;
                }

                var next = last is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && last.IsAttachedToVisualTree()
                    ? last
                    : fallback();
                next?.Focus(NavigationMethod.Tab);
            },
            DispatcherPriority.Loaded);
    }
}
