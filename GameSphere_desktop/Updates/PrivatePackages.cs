using Velopack.Locators;

namespace GameSphere_desktop.Updates;

/// <summary>
/// Where the packages wait to be installed on Linux. Velopack uses a folder of <c>/var/tmp</c> that anybody of the PC can
/// make, and installs from it without looking at the hash again; this one is of the person only.
/// </summary>
public static class PrivatePackages
{
    private const UnixFileMode OnlyOwner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode Others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>In the cache of the person, and never in the data of the app.</summary>
    public static string Folder(string? cacheHome, string home, string data)
    {
        var inside = Path.TrimEndingDirectorySeparator(data) + Path.DirectorySeparatorChar;
        var cache = !string.IsNullOrEmpty(cacheHome) && Path.IsPathFullyQualified(cacheHome)
            && !(Path.GetFullPath(cacheHome) + Path.DirectorySeparatorChar).StartsWith(inside, StringComparison.Ordinal)
                ? cacheHome
                : Path.Combine(home, ".cache");
        return Path.Combine(cache, AppPackage.Id, "packages");
    }

    /// <summary>Makes the folder for the person only, and the one that holds it.</summary>
    /// <returns>Null when it cannot be trusted: a link, of somebody else or open to others.</returns>
    public static string? Open(string folder, IErrorLog? log)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            foreach (var part in new[] { Path.GetDirectoryName(folder)!, folder })
            {
                Directory.CreateDirectory(part, OnlyOwner);
                if (new DirectoryInfo(part).LinkTarget is not null || (File.GetUnixFileMode(part) & Others) != 0)
                {
                    throw new UnauthorizedAccessException("The folder of the packages is a link or open to others.");
                }

                // The system only lets the owner change the mode.
                File.SetUnixFileMode(part, OnlyOwner);
            }

            return folder;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log?.Write("Update.Packages", exception);
            return null;
        }
    }
}

/// <summary>The locator of Velopack with another folder for the packages.</summary>
/// <param name="packages">Null when there is none to trust, and then nothing is downloaded.</param>
[System.Runtime.Versioning.SupportedOSPlatform("linux")]
public sealed class PrivateLinuxLocator(string? packages) : LinuxVelopackLocator(null, null)
{
    public override string? PackagesDir => packages;
}
