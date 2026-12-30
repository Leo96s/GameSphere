using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Saves;

/// <summary>Why a file is not kept as a save.</summary>
public enum SaveFlaw
{
    None,
    Missing,
    Link,
    Empty,
    TooLarge,
    Type,
    /// <summary>It never stayed the same while it was read.</summary>
    Changing,
    /// <summary>It may be a save: it just could not be read.</summary>
    Unreadable,
}

/// <summary>What can be a save, and how a save is read.</summary>
public static class SaveRules
{
    public const long MaxBytes = 50L * 1024 * 1024;
    private const int MaxRepeats = 3;

    private static readonly HashSet<string> IgnoredFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "log", "logs", "crash", "crashes", "crashdumps", "temp", "tmp", "cef", "screenshot", "screenshots", "telemetry", "analytics",
        "sentry", "eossdk", "dxvk", "pipeline", "pipelines", "thumbnail", "thumbnails", "Microsoft", "Ubisoft Game Launcher", "KRLauncher",
    };

    // Not "crash", because a game can have it in its name.
    private static readonly string[] IgnoredFolderStarts = ["shader", "webview", "crashreport"];
    private static readonly string[] IgnoredFolderEnds = ["cache", "caches"];

    private static readonly HashSet<string> IgnoredExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".txt", ".tmp", ".temp", ".dmp", ".mdmp", ".ini", ".cfg", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".html", ".lock",
        ".old", ".bak", ".backup", ".vdf", ".lnk", ".reg", ".exe", ".dll", ".so", ".pdf", ".zip", ".rar", ".7z",
    };

    private static readonly string[] IgnoredNames = ["settings", "config", "options", "preferences"];

    private static readonly HashSet<string> SaveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sav", ".save", ".savegame", ".savedata", ".sl2", ".sl3", ".es3", ".ess", ".fos", ".rpgsave", ".rvdata2", ".lsv",
    };

    private static readonly HashSet<string> SaveFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "saves", "savegames", "savedata", "save",
    };

    // The same list as the server, which refuses these.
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

    public static bool IsRefused(ReadOnlySpan<byte> start)
    {
        foreach (var signature in RefusedSignatures)
        {
            if (start.StartsWith(signature))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsIgnoredFolder(string name, string parent)
        => IgnoredFolders.Contains(name)
            || IgnoredFolderStarts.Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
            || IgnoredFolderEnds.Any(end => name.EndsWith(end, StringComparison.OrdinalIgnoreCase))
            || (name.Equals("Launcher", StringComparison.OrdinalIgnoreCase)
                && (parent.Equals("Social Club", StringComparison.OrdinalIgnoreCase)
                    || parent.Equals("Rockstar Games", StringComparison.OrdinalIgnoreCase)));

    public static bool IsIgnoredType(string path) => IgnoredExtensions.Contains(Path.GetExtension(path));

    public static bool IsIgnoredFile(string path)
    {
        var name = Path.GetFileName(path);
        return IsIgnoredType(name)
            || IgnoredNames.Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
            || name.Equals("player.log", StringComparison.OrdinalIgnoreCase)
            || name.Equals("steam_autocloud.vdf", StringComparison.OrdinalIgnoreCase);
    }

    public static bool HasSign(string path)
    {
        var name = Path.GetFileName(path);
        return SaveExtensions.Contains(Path.GetExtension(name))
            || (name.Contains("save", StringComparison.OrdinalIgnoreCase) && !name.Contains("unsaved", StringComparison.OrdinalIgnoreCase))
            || SaveFolderNames.Contains(Path.GetFileName(Path.GetDirectoryName(path)) ?? "")
            || name.StartsWith("SRDR", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("SGTA", StringComparison.OrdinalIgnoreCase)
            || name.Equals("USR-DATA", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What the size and the start of a file say of it.</summary>
    public static SaveFlaw Check(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return SaveFlaw.Missing;
            }

            if (info.Length is 0 or > MaxBytes)
            {
                return info.Length == 0 ? SaveFlaw.Empty : SaveFlaw.TooLarge;
            }

            return StartsRefused(path) ? SaveFlaw.Type : SaveFlaw.None;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return SaveFlaw.Missing;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return SaveFlaw.Unreadable;
        }
    }

    /// <summary>The start of the file is of a type that the site refuses.</summary>
    /// <exception cref="IOException">It could not be read.</exception>
    internal static bool StartsRefused(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> start = stackalloc byte[4];
        return IsRefused(start[..file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)]);
    }

    /// <summary>No part of the path is a link.</summary>
    internal static bool IsWithoutLinks(string path) => RealPath.Comparer.Equals(RealPath.Of(path), path);

    /// <summary>The whole content, as it was at one moment. Null when <paramref name="flaw"/> says why not.</summary>
    /// <exception cref="IOException">It could not be read.</exception>
    internal static byte[]? Read(string path, out SaveFlaw flaw) => Read(path, out flaw, out _);

    /// <param name="modifiedAt">The date of the file that was the same before and after the content was read.</param>
    internal static byte[]? Read(string path, out SaveFlaw flaw, out DateTimeOffset? modifiedAt)
    {
        modifiedAt = null;
        for (var repeats = 0; repeats <= MaxRepeats; repeats++)
        {
            // Looked at again each time, because a link can have taken its place.
            if (!IsWithoutLinks(path))
            {
                flaw = SaveFlaw.Link;
                return null;
            }

            var before = new FileInfo(path);
            before.Refresh();
            if (!before.Exists || before.Length is 0 or > MaxBytes)
            {
                flaw = !before.Exists ? SaveFlaw.Missing : before.Length == 0 ? SaveFlaw.Empty : SaveFlaw.TooLarge;
                return null;
            }

            var (length, changed) = (before.Length, before.LastWriteTimeUtc);
            byte[] content;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                content = new byte[length];
                if (file.ReadAtLeast(content, content.Length, throwOnEndOfStream: false) != content.Length)
                {
                    continue;
                }
            }

            var after = new FileInfo(path);
            after.Refresh();
            if (after.Exists && after.Length == length && after.LastWriteTimeUtc == changed)
            {
                flaw = IsRefused(content) ? SaveFlaw.Type : SaveFlaw.None;
                modifiedAt = new DateTimeOffset(changed);
                return flaw == SaveFlaw.None ? content : null;
            }
        }

        flaw = SaveFlaw.Changing;
        return null;
    }
}
