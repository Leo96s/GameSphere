using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>The memory card at the size of an icon.</summary>
public sealed class MiniCard : Control
{
    public static readonly StyledProperty<int> ColourNumberProperty = AvaloniaProperty.Register<MiniCard, int>(nameof(ColourNumber), -1);

    private static readonly Size Whole = new(24, 30);
    private static readonly Geometry Body = Geometry.Parse("M3 1h15l4 4v20a1 1 0 0 1 -1 1H3a1 1 0 0 1 -1 -1V2a1 1 0 0 1 1 -1z");
    private static readonly Geometry Depth = Geometry.Parse("M3 3h15l4 4v21H3a1 1 0 0 1 -1 -1V4a1 1 0 0 1 1 -1z");

    static MiniCard() => AffectsRender<MiniCard>(ColourNumberProperty);

    public int ColourNumber
    {
        get => GetValue(ColourNumberProperty);
        set => SetValue(ColourNumberProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var colour = CardColours.Get(ColourNumber);
        context.DrawGeometry(CardColours.Mix(colour, 0.58, Colors.Black), null, Depth);
        context.DrawGeometry(new SolidColorBrush(colour), null, Body);
        context.DrawRectangle(CardColours.Mix(colour, 0.52, Colors.Black), null, new Rect(6, 1, 9, 3));
        context.DrawRectangle(CardColours.Find<IBrush>("Paper"), null, new Rect(5, 7, 14, 11));
    }

    protected override Size MeasureOverride(Size availableSize) => Whole;
}
