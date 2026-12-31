using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The icon is never empty: without the image, the symbol shows on the colour of the difficulty.</summary>
[Collection(nameof(TestDesk))]
public sealed class AchievementIconTests
{
    /// <summary>A red square, as the file of an official image.</summary>
    internal static void Picture(string path)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var drawing = bitmap.CreateDrawingContext())
        {
            drawing.FillRectangle(Brushes.Red, new Rect(0, 0, 64, 64));
        }

        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private static Color PixelAt(Control control, int x, int y)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        bitmap.Render(control);
        var pixels = new byte[64 * 64 * 4];
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, 64, 64), pin.AddrOfPinnedObject(), pixels.Length, 64 * 4);
        }
        finally
        {
            pin.Free();
        }

        var at = (y * 64 + x) * 4;
        return bitmap.Format == PixelFormat.Rgba8888
            ? Color.FromArgb(pixels[at + 3], pixels[at], pixels[at + 1], pixels[at + 2])
            : Color.FromArgb(pixels[at + 3], pixels[at + 2], pixels[at + 1], pixels[at]);
    }

    private static (ShownView Shown, AchievementIcon Icon) Show(AchievementIcon icon)
    {
        (icon.Width, icon.Height) = (64, 64);
        (icon.HorizontalAlignment, icon.VerticalAlignment) =
            (Avalonia.Layout.HorizontalAlignment.Left, Avalonia.Layout.VerticalAlignment.Top);
        var shown = new ShownView(new Border { Child = icon }, new object(), 200, 200);
        return (shown, icon);
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("missing")]
    [InlineData("broken")]
    public async Task With_no_image_or_one_that_fails_it_shows_the_symbol_on_its_colour(string? kind)
    {
        using var data = new Sync.TemporaryData();
        var path = kind is null ? null : data.Folder.FilePath(kind);
        if (kind == "broken")
        {
            File.WriteAllText(path!, "not an image");
        }

        var (shown, icon) = Show(new AchievementIcon { Symbol = "trophy", Difficulty = AchievementDifficulty.Hard, Path = path });
        using var _ = shown;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        shown.Settle();

        Assert.False(icon.ShowsPicture);
        Assert.Equal(Color.Parse("#2F5FA8"), PixelAt(icon, 6, 32));
        // The symbol is white and in the middle.
        Assert.Contains(Enumerable.Range(14, 36), x => PixelAt(icon, x, 30) == Colors.White);
    }

    [AvaloniaTheory]
    [InlineData(true, "#2F5FA8")]
    [InlineData(false, "#2B3947")]
    public void It_has_the_colour_of_the_difficulty_only_when_won(bool isDone, string colour)
    {
        var (shown, icon) = Show(new AchievementIcon { Difficulty = AchievementDifficulty.Hard, IsDone = isDone });
        using var _ = shown;

        Assert.Equal(Color.Parse(colour), PixelAt(icon, 6, 32));
    }

    [AvaloniaFact]
    public async Task The_image_takes_the_place_of_the_symbol_once_loaded()
    {
        using var data = new Sync.TemporaryData();
        var path = data.Folder.FilePath("picture");
        Picture(path);
        var (shown, icon) = Show(new AchievementIcon { Difficulty = AchievementDifficulty.Hard });
        using var _ = shown;

        icon.Path = path;
        // While it loads, the symbol.
        Assert.False(icon.ShowsPicture);
        Assert.Equal(Color.Parse("#2F5FA8"), PixelAt(icon, 6, 32));

        await TestDesk.Until(() => icon.ShowsPicture);
        shown.Settle();
        Assert.Equal(Colors.Red, PixelAt(icon, 6, 32));

        icon.Path = null;
        Assert.False(icon.ShowsPicture);
    }

    [AvaloniaFact]
    public async Task The_image_of_one_not_won_has_no_colour_of_its_own()
    {
        using var data = new Sync.TemporaryData();
        var path = data.Folder.FilePath("picture");
        Picture(path);
        var (shown, icon) = Show(new AchievementIcon { Difficulty = AchievementDifficulty.Hard, IsDone = false, Path = path });
        using var _ = shown;
        await TestDesk.Until(() => icon.ShowsPicture);
        shown.Settle();

        var seen = PixelAt(icon, 6, 32);
        Assert.InRange(seen.R, 0, 110);
        Assert.InRange(Math.Abs(seen.R - seen.B), 0, 40);
    }
}
