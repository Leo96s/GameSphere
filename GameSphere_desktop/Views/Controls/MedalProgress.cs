using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>Ten blocks. The last one fills partly, so 84% looks like 84%. The text next to it says the numbers.</summary>
public sealed class MedalProgress : Control
{
    public static readonly StyledProperty<double> RatioProperty = AvaloniaProperty.Register<MedalProgress, double>(nameof(Ratio));
    public static readonly StyledProperty<bool> IsEarnedProperty = AvaloniaProperty.Register<MedalProgress, bool>(nameof(IsEarned));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<MedalProgress>();

    private const int Cells = 10;
    private const double Gap = 3;

    static MedalProgress()
    {
        AffectsRender<MedalProgress>(RatioProperty, IsEarnedProperty, ForegroundProperty);
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<MedalProgress>(AccessibilityView.Raw);
    }

    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public bool IsEarned
    {
        get => GetValue(IsEarnedProperty);
        set => SetValue(IsEarnedProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = (Bounds.Width - (Gap * (Cells - 1))) / Cells;
        var fill = IsEarned && this.TryFindResource("Earned", ActualThemeVariant, out var found) && found is IBrush earned
            ? earned
            : Foreground;
        for (var i = 0; i < Cells; i++)
        {
            var cell = new Rect(i * (width + Gap), 0, width, Bounds.Height).Deflate(0.75);
            var part = Math.Clamp((Ratio * Cells) - i, 0, 1);
            if (part > 0)
            {
                context.DrawRectangle(fill, null, cell.WithWidth(cell.Width * part), 2, 2);
            }

            context.DrawRectangle(null, new Pen(Foreground, 1.5), cell, 2, 2);
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(Math.Min(availableSize.Width, 220), 14);
}
