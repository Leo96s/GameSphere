using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace GameSphere_desktop.Views.Controls;

/// <summary>What a view can say of any control.</summary>
public static class Look
{
    /// <summary>The icon of a button.</summary>
    public static readonly AttachedProperty<Geometry?> IconProperty =
        AvaloniaProperty.RegisterAttached<Control, Geometry?>("Icon", typeof(Look));

    /// <summary>Takes the focus when it appears, as the first button of a dialog.</summary>
    public static readonly AttachedProperty<bool> FocusWhenShownProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("FocusWhenShown", typeof(Look));

    static Look() => FocusWhenShownProperty.Changed.AddClassHandler<Control>((control, change) =>
    {
        if (change.GetNewValue<bool>())
        {
            control.AttachedToVisualTree += (_, _) => FocusSoon(control);
        }
    });

    public static Geometry? GetIcon(Control control) => control.GetValue(IconProperty);

    public static void SetIcon(Control control, Geometry? value) => control.SetValue(IconProperty, value);

    public static bool GetFocusWhenShown(Control control) => control.GetValue(FocusWhenShownProperty);

    public static void SetFocusWhenShown(Control control, bool value) => control.SetValue(FocusWhenShownProperty, value);

    // Before the first layout it cannot take the focus.
    private static void FocusSoon(Control control) =>
        Dispatcher.UIThread.Post(() => control.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
}
