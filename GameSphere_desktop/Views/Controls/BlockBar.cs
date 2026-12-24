using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>A progress as a row of blocks. The text next to it says the same in words.</summary>
public sealed class BlockBar : Control
{
    private const double Gap = 2;
    // A block with very little in it would not be seen.
    private const double LeastFill = 3;

    public static readonly StyledProperty<double> RatioProperty = AvaloniaProperty.Register<BlockBar, double>(nameof(Ratio));

    public static readonly StyledProperty<int> BlocksProperty = AvaloniaProperty.Register<BlockBar, int>(nameof(Blocks), 10);

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<BlockBar>();

    static BlockBar() => AffectsRender<BlockBar>(RatioProperty, BlocksProperty, ForegroundProperty, IsEarnedProperty);

    public static readonly StyledProperty<bool> IsEarnedProperty = AvaloniaProperty.Register<BlockBar, bool>(nameof(IsEarned), true);

    /// <summary>What the blocks count was won, and not only reached so far.</summary>
    public bool IsEarned
    {
        get => GetValue(IsEarnedProperty);
        set => SetValue(IsEarnedProperty, value);
    }

    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public int Blocks
    {
        get => GetValue(BlocksProperty);
        set => SetValue(BlocksProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var fill = IsEarned ? Brush("Earned") : Foreground;
        var edge = IsEarned ? Brush("EarnedEdge") : Foreground;
        Draw(context, new Rect(Bounds.Size), Ratio, Blocks, Gap, new Pen(Foreground, 1.5), fill, new Pen(edge, 1.5));
    }

    /// <summary>The last block fills partly, so that 84% looks like 84% and the first thing won is already seen.</summary>
    internal static void Draw(
        DrawingContext context, Rect place, double ratio, int blocks, double gap, IPen empty, IBrush? fill, IPen filled)
    {
        var width = (place.Width - (gap * (blocks - 1))) / blocks;
        for (var i = 0; i < blocks; i++)
        {
            var block = new Rect(place.X + (i * (width + gap)), place.Y, width, place.Height).Deflate(0.75);
            var part = Math.Clamp((ratio * blocks) - i, 0, 1);
            if (part > 1e-9)
            {
                using (context.PushClip(new RoundedRect(block, 2)))
                {
                    context.FillRectangle(fill!, block.WithWidth(Math.Max(block.Width * part, Math.Min(LeastFill, block.Width))));
                }
            }

            context.DrawRectangle(null, part > 1e-9 ? filled : empty, block, 2, 2);
        }
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var found) ? found as IBrush : null;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 160 : Math.Min(availableSize.Width, 576), 12);
}
