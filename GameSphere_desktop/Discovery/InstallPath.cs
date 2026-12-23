namespace GameSphere_desktop.Discovery;

/// <summary>Turns a path written by a store into one that exists in this PC.</summary>
internal static class InstallPath
{
    /// <summary>Null when nothing is there, or when it could be in more than one disk.</summary>
    public static string? Resolve(string? path, SearchPlace origin, IReadOnlyList<SearchPlace> places, IErrorLog log)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0'))
        {
            return null;
        }

        var hasDrive = path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
        if (OperatingSystem.IsWindows())
        {
            // Only drive letters: opening \\server\share would send the person's credentials to that server.
            return hasDrive && new DriveInfo(path[..1]).DriveType != DriveType.Network ? Existing(path) : null;
        }

        return hasDrive ? InDisks(path[3..], origin, places, log)
            : path[0] == '/' ? Existing(path)
            : null;
    }

    private static string? Existing(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return full != Path.GetPathRoot(full) && Path.Exists(full) ? full : null;
    }

    private static string? InDisks(string relativePath, SearchPlace origin, IReadOnlyList<SearchPlace> places, IErrorLog log)
    {
        if (relativePath.Trim('/', '\\').Length == 0)
        {
            return null;
        }

        var found = places
            .Where(place => place.Kind != PlaceKind.Home)
            .OrderByDescending(place => place == origin)
            .Select(place => (Place: place, Path: InDisk(relativePath, place, log)))
            .Where(match => match.Path is not null)
            .DistinctBy(match => RealPath.Of(match.Path!), RealPath.Comparer)
            .ToList();

        // Files do not say which disk had the letter, so two matches are only settled by the disk of the file itself.
        return found.Count == 1 ? found[0].Path : InDiskOf(origin, found);
    }

    private static string? InDisk(string relativePath, SearchPlace place, IErrorLog log)
    {
        var root = DiskFolder.Open(place.Root, log);
        return root?.Folder(relativePath)?.Path ?? root?.File(relativePath);
    }

    private static string? InDiskOf(SearchPlace origin, IEnumerable<(SearchPlace Place, string? Path)> found)
        => found.FirstOrDefault(match => match.Place == origin).Path;
}
