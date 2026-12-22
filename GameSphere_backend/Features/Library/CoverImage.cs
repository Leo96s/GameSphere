namespace GameSphere_backend.Features.Library;

/// <summary>
/// Recognises the accepted images by their first bytes. The name and the type sent by the client are
/// never used, and anything else, such as SVG or a page, is refused.
/// </summary>
public static class CoverImage
{
    private const int HeaderLength = 12;

    /// <returns>The content type, or null when the file is not an accepted image.</returns>
    public static async Task<string?> DetectAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var start = new byte[HeaderLength];
        await using var content = file.OpenReadStream();
        var length = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        return Detect(start.AsSpan(0, length));
    }

    private static string? Detect(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        return start.Length >= HeaderLength && start.StartsWith("RIFF"u8) && start[8..].StartsWith("WEBP"u8) ? "image/webp" : null;
    }
}
