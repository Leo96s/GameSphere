using Avalonia;
using Avalonia.Controls;

namespace GameSphere_desktop.Views.Controls;

/// <summary>Columns of the same width, where each line is as tall as its tallest, so that one open list does not stretch all.</summary>
public sealed class MedalColumns : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<MedalColumns, int>(nameof(Columns), 2);

    private const double Between = 32;

    static MedalColumns() => AffectsMeasure<MedalColumns>(ColumnsProperty);

    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width;
        var one = new Size(Math.Max(0, (width - (Between * (Columns - 1))) / Columns), double.PositiveInfinity);
        foreach (var child in Children)
        {
            child.Measure(one);
        }

        var lines = Children.Chunk(Columns).Select(line => line.Max(child => child.DesiredSize.Height)).ToList();
        return new Size(width, lines.Sum() + (Between * Math.Max(0, lines.Count - 1)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = Math.Max(0, (finalSize.Width - (Between * (Columns - 1))) / Columns);
        var y = 0.0;
        foreach (var line in Children.Chunk(Columns))
        {
            var height = line.Max(child => child.DesiredSize.Height);
            for (var i = 0; i < line.Length; i++)
            {
                line[i].Arrange(new Rect(i * (width + Between), y, width, height));
            }

            y += height + Between;
        }

        return finalSize;
    }
}
