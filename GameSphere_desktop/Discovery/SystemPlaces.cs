using System.Text.RegularExpressions;

namespace GameSphere_desktop.Discovery;

/// <summary>The disks connected to this PC right now, never the ones on a network.</summary>
public sealed partial class SystemPlaces(IErrorLog log) : IPlaces
{
    private static readonly HashSet<string> DiskTypes =
        ["ext4", "btrfs", "xfs", "ntfs", "ntfs3", "fuseblk", "vfat", "exfat", "f2fs"];

    private static readonly string[] SystemFolders = ["/boot", "/efi", "/var", "/usr", "/nix", "/snap"];

    public IReadOnlyList<SearchPlace> Current() => OperatingSystem.IsWindows() ? WindowsDrives() : LinuxPlaces();

    /// <summary>The mount points in the text of /proc/mounts that are disks and not part of the system.</summary>
    public static IReadOnlyList<string> ParseMounts(string text)
        => text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' '))
            .Where(fields => fields.Length > 2 && DiskTypes.Contains(fields[2]))
            .Select(fields => Unescape(fields[1]))
            .Where(path => !IsSystem(path))
            .Distinct()
            .ToList();

    private static bool IsSystem(string path)
    {
        // A home may be a mount of its own; a disk mounted further inside it is still a disk.
        var isHome = path == "/home" || (path.StartsWith("/home/", StringComparison.Ordinal) && path.Count(letter => letter == '/') == 2);
        return path == "/" || isHome
            || SystemFolders.Any(folder => path == folder || path.StartsWith(folder + "/", StringComparison.Ordinal));
    }

    // Spaces and a few other characters are written as \040, in octal.
    private static string Unescape(string path)
        => OctalCode().Replace(path, code => ((char)Convert.ToInt32(code.Groups[1].Value, 8)).ToString());

    [GeneratedRegex(@"\\([0-3][0-7]{2})")]
    private static partial Regex OctalCode();

    private List<SearchPlace> LinuxPlaces()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var places = new List<SearchPlace>();
        if (home.Length > 0)
        {
            places.Add(new SearchPlace(home, PlaceKind.Home));
        }

        try
        {
            places.AddRange(ParseMounts(File.ReadAllText("/proc/mounts"))
                .Where(path => path != home && Directory.Exists(path))
                .Select(path => new SearchPlace(path, PlaceKind.Disk)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write("Discovery disks", error);
        }

        return places;
    }

    private List<SearchPlace> WindowsDrives()
    {
        try
        {
            var system = Path.GetPathRoot(Environment.SystemDirectory);
            return DriveInfo.GetDrives()
                .Where(drive => drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady)
                .Select(drive => new SearchPlace(
                    drive.Name,
                    drive.Name.Equals(system, StringComparison.OrdinalIgnoreCase) ? PlaceKind.System : PlaceKind.Disk))
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write("Discovery disks", error);
            return [];
        }
    }
}
