using System.Globalization;
using System.Text;

namespace GameSphere_desktop.Discovery;

/// <summary>The <c>steam_appid.txt</c> next to a program, with the number of the game that it says it is to Steam.</summary>
internal static class SteamAppIdFile
{
    private const string Name = "steam_appid.txt";
    private const int MaxBytes = 32;
    private const int LevelsAbove = 3;
    // The public example of Steam, which programs of no game in particular use.
    private const int Example = 480;

    /// <summary>
    /// The number in the file nearest to the program: in its folder or in up to 3 above it, never above the folder of the game
    /// and never in the root of a disk. Null when there is none, or the nearest one cannot be trusted.
    /// </summary>
    /// <param name="program">The real path of the program.</param>
    /// <param name="gameFolder">The real path of the folder of the game, when it is known.</param>
    /// <param name="diskRoots">The real paths of the disks of this PC.</param>
    public static int? Read(string program, string? gameFolder, IReadOnlyList<string> diskRoots, IErrorLog log)
    {
        var folders = Folders(program, gameFolder, diskRoots);
        // Links that leave the highest of these folders are not followed.
        foreach (var folder in folders)
        {
            if (DiskFolder.Open(folder, log, folders[^1])?.File(Name) is { } file)
            {
                return Parse(file, log);
            }
        }

        return null;
    }

    private static List<string> Folders(string program, string? gameFolder, IReadOnlyList<string> diskRoots)
    {
        var folders = new List<string>();
        var folder = Path.GetDirectoryName(program);
        while (folder is not null && folders.Count <= LevelsAbove && folder != Path.GetPathRoot(folder)
            && !diskRoots.Contains(folder, RealPath.Comparer))
        {
            folders.Add(folder);
            if (gameFolder is not null && RealPath.Comparer.Equals(folder, gameFolder))
            {
                break;
            }

            folder = Path.GetDirectoryName(folder);
        }

        return folders;
    }

    private static int? Parse(string file, IErrorLog log)
    {
        try
        {
            using var stream = StoreFile.Open(file, MaxBytes);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Trim('\0', ' ', '\t', '\r', '\n');
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
            {
                return number == Example ? null : number;
            }

            log.Write("Discovery " + Name, new InvalidDataException("Not a Steam number."));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            log.Write("Discovery " + Name, error);
        }

        return null;
    }
}
