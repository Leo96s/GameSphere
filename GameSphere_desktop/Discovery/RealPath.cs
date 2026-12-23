namespace GameSphere_desktop.Discovery;

/// <summary>Follows every link in a path, so that the same folder always has the same name.</summary>
internal static class RealPath
{
    private const int MaxLinks = 40;

    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static string Of(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        for (var links = 0; links <= MaxLinks; links++)
        {
            var next = FollowFirstLink(full);
            if (next is null)
            {
                return full;
            }

            full = next;
        }

        throw new IOException("Too many links.");
    }

    public static bool IsInside(string realPath, string realRoot)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var prefix = Path.EndsInDirectorySeparator(realRoot) ? realRoot : realRoot + Path.DirectorySeparatorChar;
        return Comparer.Equals(realPath, realRoot) || realPath.StartsWith(prefix, comparison);
    }

    private static string? FollowFirstLink(string full)
    {
        var current = Path.GetPathRoot(full)!;
        var parts = full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            var entry = Path.Combine(current, parts[i]);
            if (new DirectoryInfo(entry).LinkTarget is { } target)
            {
                var rest = Path.Combine([Path.Combine(current, target), .. parts[(i + 1)..]]);
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(rest));
            }

            current = entry;
        }

        return null;
    }
}
