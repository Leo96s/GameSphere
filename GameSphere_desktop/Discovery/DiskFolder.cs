namespace GameSphere_desktop.Discovery;

/// <summary>
/// A folder to look in. Names are found whatever their case, because Windows disks are also read on Linux,
/// and links that leave <c>boundary</c> (a real path) are treated as if they were not there.
/// </summary>
internal sealed class DiskFolder
{
    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        MatchType = MatchType.Simple,
    };

    private readonly string _boundary;
    private readonly IErrorLog _log;

    private DiskFolder(string path, string boundary, IErrorLog log)
    {
        Path = path;
        _boundary = boundary;
        _log = log;
    }

    public string Path { get; }

    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Opens a folder that exists. Without a boundary, the folder itself is the limit.</summary>
    public static DiskFolder? Open(string path, IErrorLog log, string? boundary = null)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        try
        {
            var full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
            return new DiskFolder(full, boundary ?? RealPath.Of(full), log);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write("Discovery folder", error);
            return null;
        }
    }

    /// <summary>Finds a folder below this one. The path may use either kind of slash.</summary>
    public DiskFolder? Folder(string relativePath)
    {
        var folder = this;
        foreach (var name in Split(relativePath))
        {
            var next = folder.Entry(name, Directory.Exists);
            if (next is null)
            {
                return null;
            }

            folder = new DiskFolder(next, _boundary, _log);
        }

        return folder;
    }

    /// <summary>Finds a file below this folder. The path may use either kind of slash.</summary>
    public string? File(string relativePath)
    {
        var names = Split(relativePath);
        return names.Length == 0
            ? null
            : Folder(string.Join('/', names[..^1]))?.Entry(names[^1], System.IO.File.Exists);
    }

    public IReadOnlyList<DiskFolder> Folders()
        => [.. List(folder => folder.EnumerateDirectories("*", Everything)).Select(path => new DiskFolder(path, _boundary, _log))];

    public IReadOnlyList<string> Files()
        => List(folder => folder.EnumerateFiles("*", Everything));

    private static string[] Split(string relativePath)
        => relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private string? Entry(string name, Func<string, bool> exists)
    {
        // A colon would turn the name into another drive on Windows.
        if (name is "." or ".." || name.Contains('\0') || (OperatingSystem.IsWindows() && name.Contains(':')))
        {
            return null;
        }

        var exact = System.IO.Path.Combine(Path, name);
        if (exists(exact))
        {
            return StaysInside(exact) ? exact : null;
        }

        return List(folder => folder.EnumerateFileSystemInfos("*", Everything))
            .FirstOrDefault(path => System.IO.Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase) && exists(path));
    }

    private IReadOnlyList<string> List(Func<DirectoryInfo, IEnumerable<FileSystemInfo>> entries)
    {
        try
        {
            return
            [
                .. entries(new DirectoryInfo(Path))
                    .Where(entry => !entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || StaysInside(entry.FullName))
                    .Select(entry => entry.FullName)
                    .Order(StringComparer.Ordinal),
            ];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _log.Write("Discovery folder", error);
            return [];
        }
    }

    private bool StaysInside(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is null || RealPath.IsInside(RealPath.Of(path), _boundary);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _log.Write("Discovery link", error);
            return false;
        }
    }
}
