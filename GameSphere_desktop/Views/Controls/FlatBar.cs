using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>A progress of the achievements, in one piece. The text next to it says the same in words.</summary>
public sealed class FlatBar : Control
{
    private const double Radius = 2;
    // Very little would not be seen.
    private const double LeastFill = 2;

    public static readonly StyledProperty<double> RatioProperty = AvaloniaProperty.Register<FlatBar, double>(nameof(Ratio));

    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<FlatBar, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<FlatBar, IBrush?>(nameof(Track));

    static FlatBar() => AffectsRender<FlatBar>(RatioProperty, FillProperty, TrackProperty);

    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Track, null, new RoundedRect(new Rect(Bounds.Size), Radius));
        if (Ratio > 0)
        {
            var width = Math.Max(LeastFill, Bounds.Width * Math.Min(1, Ratio));
            context.DrawRectangle(Fill, null, new RoundedRect(new Rect(0, 0, width, Bounds.Height), Radius));
        }
    }
}
