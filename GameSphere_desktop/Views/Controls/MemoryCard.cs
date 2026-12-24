using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>The memory card that stands for a game or for this PC. Its child is on the label.</summary>
public sealed class MemoryCard : Decorator
{
    private const double Width0 = 240;
    private const double Height0 = 308;
    private const double Pins = 8;

    public static readonly StyledProperty<int> ColourNumberProperty = AvaloniaProperty.Register<MemoryCard, int>(nameof(ColourNumber), -1);

    public static readonly StyledProperty<double> InsetProperty = AvaloniaProperty.Register<MemoryCard, double>(nameof(Inset));

    public static readonly StyledProperty<bool> IsMissingProperty = AvaloniaProperty.Register<MemoryCard, bool>(nameof(IsMissing));

    public static readonly StyledProperty<double> ProgressProperty = AvaloniaProperty.Register<MemoryCard, double>(nameof(Progress), -1);

    private static readonly Rect Label = new(20, 44, 200, 192);
    // On the body of the card, under the label.
    private static readonly Rect Strip = new(20, 254, 200, 23);
    private static readonly Geometry Body = Geometry.Parse(
        "M20 6H204L234 36V286a14 14 0 0 1 -14 14H156c-8 -9 -64 -9 -72 0H20a14 14 0 0 1 -14 -14V20a14 14 0 0 1 14 -14Z");
    private static readonly Geometry Light = Geometry.Parse("M8 284V20A12 12 0 0 1 20 8H203");
    private static readonly Geometry Shade = Geometry.Parse("M205 9l27 28V286a12 12 0 0 1 -12 12h-63M83 298H22");
    private static readonly Geometry Dark = Geometry.Parse("M52 6h124v22a4 4 0 0 1 -4 4H56a4 4 0 0 1 -4 -4zM33 15l8 12H25z");
    private static readonly Geometry ThinLight = Geometry.Parse("M25.500 28h15.500M20 241.500h200a5 5 0 0 0 5 -5V50");

    static MemoryCard()
    {
        AffectsRender<MemoryCard>(ColourNumberProperty, ProgressProperty);
        AffectsMeasure<MemoryCard>(InsetProperty, IsMissingProperty);
    }

    public int ColourNumber
    {
        get => GetValue(ColourNumberProperty);
        set => SetValue(ColourNumberProperty, value);
    }

    /// <summary>How much of the game is done, shown in blocks under the label. Below zero there are none.</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>The space around the card, as a part of the whole width.</summary>
    public double Inset
    {
        get => GetValue(InsetProperty);
        set => SetValue(InsetProperty, value);
    }

    /// <summary>Only takes the space of a card.</summary>
    public bool IsMissing
    {
        get => GetValue(IsMissingProperty);
        set => SetValue(IsMissingProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (IsMissing)
        {
            return;
        }

        var colour = CardColours.Get(ColourNumber);
        var dark = CardColours.Mix(colour, 0.52, Colors.Black);
        var light = CardColours.Mix(colour, 0.62, Colors.White);
        var place = CardRect(Bounds.Size);
        var scale = place.Width / Width0;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(place.X, place.Y)))
        {
            using (context.PushTransform(Matrix.CreateTranslation(0, 7)))
            {
                context.DrawGeometry(CardColours.Mix(colour, 0.58, Colors.Black), null, Body);
            }

            context.DrawGeometry(new SolidColorBrush(colour), null, Body);
            context.DrawGeometry(null, new Pen(light, 3, lineCap: PenLineCap.Round), Light);
            context.DrawGeometry(null, new Pen(CardColours.Mix(colour, 0.78, Colors.Black), 3, lineCap: PenLineCap.Round), Shade);
            context.DrawGeometry(dark, null, Dark);
            for (var i = 0; i < Pins; i++)
            {
                var x = 60 + (i * 14.4);
                context.DrawRectangle(CardColours.Find<IBrush>("Pin"), null, new Rect(x, 9, 10, 17), 1.5, 1.5);
                context.DrawRectangle(CardColours.Find<IBrush>("PinLit"), null, new Rect(x, 9, 10, 3), 1.5, 1.5);
            }

            context.DrawRectangle(dark, null, new Rect(16, 40, 208, 200), 9, 9);
            context.DrawGeometry(null, new Pen(light, 1.8, lineCap: PenLineCap.Round), ThinLight);
            context.DrawRectangle(CardColours.Find<IBrush>("Paper"), null, Label, 6, 6);
        }

        // Outside the scale, so that the lines and the gaps keep their width in any card.
        if (Progress >= 0)
        {
            var strip = new Rect(place.X + (Strip.X * scale), place.Y + (Strip.Y * scale), Strip.Width * scale, Strip.Height * scale);
            BlockBar.Draw(
                context, strip, Progress, 10, 2, new Pen(new SolidColorBrush(Colors.White, 0.6), 1.5), CardColours.Find<IBrush>("Earned"),
                new Pen(CardColours.Find<IBrush>("OnEarned"), 1.5));
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? Width0 : availableSize.Width;
        var card = width * (1 - (2 * Inset));
        var size = new Size(width, (card * Height0 / Width0) + (2 * Inset * width));
        Child?.Measure(LabelRect(size).Size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(LabelRect(finalSize));
        return finalSize;
    }

    private Rect CardRect(Size size)
    {
        var inset = Inset * size.Width;
        var width = size.Width - (2 * inset);
        return new Rect(inset, inset, width, width * Height0 / Width0);
    }

    private Rect LabelRect(Size size)
    {
        var card = CardRect(size);
        var scale = card.Width / Width0;
        return new Rect(card.X + (Label.X * scale), card.Y + (Label.Y * scale), Label.Width * scale, Label.Height * scale);
    }
}
