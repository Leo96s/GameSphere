using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views.Controls;

/// <summary>
/// The square of an achievement: its symbol on the flat colour of the difficulty, grey while it is not won. The official
/// image takes that place once it is read, so it is never empty. The words next to it say the same.
/// </summary>
public sealed class AchievementIcon : Control
{
    // Twice the largest it is drawn at, for dense screens.
    private const int DecodedWidth = 128;
    private const double Grid = 64;
    private const double GlyphGrid = 256;
    private const double GlyphSize = 38;
    private const double Radius = 3;

    public static readonly StyledProperty<string> SymbolProperty =
        AvaloniaProperty.Register<AchievementIcon, string>(nameof(Symbol), "star");

    public static readonly StyledProperty<AchievementDifficulty> DifficultyProperty =
        AvaloniaProperty.Register<AchievementIcon, AchievementDifficulty>(nameof(Difficulty));

    public static readonly StyledProperty<bool> IsDoneProperty = AvaloniaProperty.Register<AchievementIcon, bool>(nameof(IsDone), true);

    public static readonly StyledProperty<string?> PathProperty = AvaloniaProperty.Register<AchievementIcon, string?>(nameof(Path));

    private Bitmap? _image;
    // Out of any window, where it holds no image.
    private bool _isReleased;

    static AchievementIcon() => AffectsRender<AchievementIcon>(SymbolProperty, DifficultyProperty, IsDoneProperty);

    public string Symbol
    {
        get => GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public AchievementDifficulty Difficulty
    {
        get => GetValue(DifficultyProperty);
        set => SetValue(DifficultyProperty, value);
    }

    public bool IsDone
    {
        get => GetValue(IsDoneProperty);
        set => SetValue(IsDoneProperty, value);
    }

    /// <summary>The file of the official image, or null while there is none.</summary>
    public string? Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    private static readonly IBrush Unlit = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Colors.Black, 0.4);

    public bool ShowsPicture => _image is not null;

    public override void Render(DrawingContext context) =>
        Draw(context, Bounds.Width, Symbol, Difficulty, IsDone, _image);

    /// <summary>The same drawing for the screens and for the picture that goes with a notice.</summary>
    internal static void Draw(
        DrawingContext context, double size, string symbol, AchievementDifficulty difficulty, bool isDone, Bitmap? image)
    {
        var scale = size / Grid;
        var square = new Rect(0, 0, size, size);
        var round = new RoundedRect(square, Radius);
        if (image is not null)
        {
            using (context.PushClip(round))
            {
                if (isDone)
                {
                    context.DrawImage(image, square);
                }
                else
                {
                    // Not all the games have a grey image for it, so it takes only the light of the image, and darker.
                    context.FillRectangle(Brushes.Gray, square);
                    using (context.PushRenderOptions(new RenderOptions { BitmapBlendingMode = BitmapBlendingMode.Luminosity }))
                    {
                        context.DrawImage(image, square);
                    }

                    context.FillRectangle(Unlit, square);
                }
            }
        }
        else
        {
            context.DrawRectangle(
                new SolidColorBrush(isDone ? AchievementLooks.ColourOf(difficulty) : Color.Parse("#2B3947")), null, round);
            var glyph = GlyphSize * scale / GlyphGrid;
            var start = (size - GlyphSize * scale) / 2;
            using (context.PushTransform(Matrix.CreateScale(glyph, glyph) * Matrix.CreateTranslation(start, start)))
            {
                context.DrawGeometry(
                    isDone ? Brushes.White : new SolidColorBrush(Color.Parse("#8496A7")), null, AchievementLooks.Glyph(symbol));
            }
        }

        if (!isDone)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#34495F"))), new RoundedRect(square.Inflate(0.5), Radius));
        }
        else if (AchievementLooks.OutlineOf(difficulty) is { } outline)
        {
            // Outside the square, with a gap of two.
            context.DrawRectangle(null, new Pen(new SolidColorBrush(outline), 2), new RoundedRect(square.Inflate(3), Radius + 3));
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_isReleased)
        {
            _isReleased = false;
            Load(Path);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isReleased = true;
        _image?.Dispose();
        _image = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PathProperty)
        {
            Load(change.GetNewValue<string?>());
        }
    }

    private async void Load(string? path)
    {
        // At once, so that a recycled line does not keep the image of another.
        _image = null;
        InvalidateVisual();
        if (path is null)
        {
            return;
        }

        var image = await Task.Run(() => Decode(path));
        if (_isReleased)
        {
            image?.Dispose();
        }
        else if (path == Path)
        {
            _image = image;
            InvalidateVisual();
        }
    }

    internal static Bitmap? Decode(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Bitmap.DecodeToWidth(file, DecodedWidth);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException)
        {
            // Not an image: the symbol stays.
            return null;
        }
    }
}
