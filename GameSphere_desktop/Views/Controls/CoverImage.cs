using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace GameSphere_desktop.Views.Controls;

/// <summary>Draws an image of this PC, or nothing when it cannot be read. The top of a cover is where its title usually is.</summary>
public sealed class CoverImage : Control
{
    // Enough for the largest card on a dense screen.
    private const int DecodedWidth = 240;

    public static readonly StyledProperty<string?> PathProperty = AvaloniaProperty.Register<CoverImage, string?>(nameof(Path));

    private Bitmap? _image;
    // Out of any window, where it holds no image.
    private bool _isReleased;

    public string? Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (_image is { } image)
        {
            var place = new Rect(Bounds.Size);
            var scale = Math.Max(place.Width / image.Size.Width, place.Height / image.Size.Height);
            var shown = place.Size / scale;
            context.DrawImage(image, new Rect(new Point((image.Size.Width - shown.Width) / 2, 0), shown), place);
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
        var image = path is null ? null : await Task.Run(() => Decode(path));
        // A recycled card may already want another cover.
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

    private static Bitmap? Decode(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Bitmap.DecodeToWidth(file, DecodedWidth);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // Not an image: the card shows the title.
            return null;
        }
    }
}
