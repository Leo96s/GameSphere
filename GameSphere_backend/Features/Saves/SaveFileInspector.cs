namespace GameSphere_backend.Features.Saves;

/// <summary>Checks the name and the first bytes of an uploaded file.</summary>
public static class SaveFileInspector
{
    // Images, documents, programs and archives. Unknown content is accepted: a save without a
    // reader is still kept, and it is never executed or served as a page.
    private static readonly byte[][] RefusedSignatures =
    [
        [0x89, 0x50, 0x4E, 0x47],
        [0xFF, 0xD8, 0xFF],
        "GIF8"u8.ToArray(),
        "%PDF"u8.ToArray(),
        "MZ"u8.ToArray(),
        [0x7F, 0x45, 0x4C, 0x46],
        [0x50, 0x4B, 0x03, 0x04],
        "Rar!"u8.ToArray(),
        [0x37, 0x7A, 0xBC, 0xAF],
    ];

    public static async Task<bool> IsRefusedAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var start = new byte[4];
        await using var content = file.OpenReadStream();
        var length = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        return RefusedSignatures.Any(signature => start.AsSpan(0, length).StartsWith(signature));
    }

    /// <summary>The name to show: no folders, no control characters and a limited length.</summary>
    public static string DisplayName(string fileName)
    {
        var last = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var clean = new string(last.Where(character => !char.IsControl(character)).Take(SaveFile.MaxFileNameLength).ToArray()).Trim();
        if (clean.Length > 0 && char.IsHighSurrogate(clean[^1]))
        {
            clean = clean[..^1];
        }

        return clean.Trim('.').Length == 0 ? "save" : clean;
    }
}
