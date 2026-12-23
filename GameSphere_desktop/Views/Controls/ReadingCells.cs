using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;

namespace GameSphere_desktop.Views.Controls;

/// <summary>Ten blocks that blink while something is being read. They stay still when the system asks for less motion.</summary>
public sealed class ReadingCells : Control
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<ReadingCells>();

    private const int Cells = 10;
    private const double Gap = 3;
    private static readonly TimeSpan Blink = TimeSpan.FromMilliseconds(450);
    private DispatcherTimer? _timer;
    private bool _isOdd;

    static ReadingCells() => AffectsRender<ReadingCells>(ForegroundProperty);

    /// <summary>The system asks for less motion.</summary>
    public static bool IsStill { get; set; }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = (Bounds.Width - (Gap * (Cells - 1))) / Cells;
        var edge = new Pen(Foreground, 1.5);
        var stripe = new Pen(Foreground, 2.2);
        for (var i = 0; i < Cells; i++)
        {
            var cell = new Rect(i * (width + Gap), 0, width, Bounds.Height).Deflate(0.75);
            using (context.PushOpacity(_timer is not null && i % 2 == (_isOdd ? 1 : 0) ? 0.35 : 1))
            {
                using (context.PushClip(cell))
                {
                    for (var x = cell.X - cell.Height; x < cell.Right; x += 5.6)
                    {
                        context.DrawLine(stripe, new Point(x, cell.Bottom), new Point(x + cell.Height, cell.Y));
                    }
                }

                context.DrawRectangle(null, edge, cell, 2, 2);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(160, 13);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!IsStill)
        {
            _timer = new DispatcherTimer(Blink, DispatcherPriority.Background, (_, _) =>
            {
                _isOdd = !_isOdd;
                InvalidateVisual();
            });
            _timer.Start();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        _timer = null;
    }
}
