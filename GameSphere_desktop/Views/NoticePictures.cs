using Avalonia;
using Avalonia.Media.Imaging;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Views;

/// <summary>
/// Makes the file of the icon of a notice of the system: the official image, or the symbol when there is none. Used in
/// the thread of the window.
/// </summary>
public sealed class NoticePictures(string folder, Func<string, Task<string?>> bring, IErrorLog log, TimeProvider? clock = null)
{
    private const int Size = 128;
    // Room for the outline of the highest ones.
    private const int Margin = 8;
    private static readonly TimeSpan ImageLimit = TimeSpan.FromSeconds(2);

    /// <summary>A PNG, or null when it could not be written.</summary>
    public async Task<string?> FileAsync(NoticeIcon icon)
    {
        string? official = null;
        try
        {
            if (icon.IconUrl is { } url)
            {
                official = await bring(url).WaitAsync(ImageLimit, clock ?? TimeProvider.System);
            }
        }
        catch (Exception exception)
        {
            log.Write("Notices.Image", exception);
        }

        try
        {
            using var image = official is null ? null : AchievementIcon.Decode(official);
            var name = image is null ? $"{icon.Symbol}-{icon.Difficulty}" : $"{Path.GetFileName(official)}-{icon.Difficulty}";
            var path = Path.Combine(folder, $"notice-{name}.png");
            if (File.Exists(path))
            {
                return path;
            }

            using var picture = new RenderTargetBitmap(new PixelSize(Size, Size));
            using (var drawing = picture.CreateDrawingContext())
            using (drawing.PushTransform(Avalonia.Matrix.CreateTranslation(Margin, Margin)))
            {
                AchievementIcon.Draw(drawing, Size - 2 * Margin, icon.Symbol, icon.Difficulty, isDone: true, image);
            }

            Directory.CreateDirectory(folder);
            // Whole or not at all, because the next notice takes what it finds.
            var writing = path + ".tmp";
            picture.Save(writing, PngBitmapEncoderOptions.Default);
            File.Move(writing, path, overwrite: true);
            return path;
        }
        catch (Exception exception)
        {
            log.Write("Notices.Picture", exception);
            return null;
        }
    }
}
