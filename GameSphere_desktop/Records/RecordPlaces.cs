using System.Globalization;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Records;

/// <summary>The only places where the record of a game is looked for, all with the number of the game.</summary>
public static class RecordPlaces
{
    private const string Ini = "achievements.ini";
    private const string Json = "achievements.json";

    /// <summary>In the folder of a prefix that stands for the Windows disk. No link that leaves it is followed.</summary>
    public static IEnumerable<string> InDrive(string driveC, int appId, IErrorLog log)
    {
        if (DiskFolder.Open(driveC, log)?.Folder("users") is not { } users)
        {
            yield break;
        }

        foreach (var file in InPublic(users.Folder("Public/Documents"), appId))
        {
            yield return file;
        }

        // By name again, which is what refuses a link that leaves.
        foreach (var user in users.Folders().Select(found => users.Folder(found.Name)).OfType<DiskFolder>())
        {
            foreach (var file in InRoaming(user.Folder("AppData/Roaming"), appId))
            {
                yield return file;
            }
        }
    }

    internal static IEnumerable<string> InPublic(DiskFolder? documents, int appId) =>
        Under(documents?.Folder("Steam"), appId, Ini);

    internal static IEnumerable<string> InRoaming(DiskFolder? roaming, int appId) => Under(roaming, appId, Ini, Json);

    // One level of folders, then the number.
    private static IEnumerable<string> Under(DiskFolder? root, int appId, params string[] names)
    {
        if (root is null)
        {
            return [];
        }

        var number = appId.ToString(CultureInfo.InvariantCulture);
        return root.Folders()
            .Select(found => root.Folder(found.Name)?.Folder(number))
            .OfType<DiskFolder>()
            .SelectMany(folder => names.Select(folder.File).OfType<string>())
            .ToList();
    }
}
