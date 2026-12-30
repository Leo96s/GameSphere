using System.Reflection;
using System.Security.Cryptography;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;

namespace GameSphere_desktop.Updates;

/// <summary>Velopack behind <see cref="IUpdater"/>.</summary>
public sealed class VelopackUpdater : IUpdater
{
    // ENOSPC and EDQUOT on Linux, ERROR_HANDLE_DISK_FULL and ERROR_DISK_FULL on Windows.
    private static readonly int[] DiskFull = OperatingSystem.IsWindows() ? [unchecked((int)0x80070027), unchecked((int)0x80070070)] : [28, 122];

    private readonly UpdateManager _manager;
    private readonly IVelopackLocator _locator;
    private readonly IErrorLog _log;
    private readonly Func<string, long> _freeSpace;

    public VelopackUpdater(IUpdateSource source, IVelopackLocator locator, IErrorLog log, Func<string, long>? freeSpace = null)
    {
        (_locator, _log) = (locator, log);
        _freeSpace = freeSpace ?? (folder => new DriveInfo(folder).AvailableFreeSpace);
        _manager = new UpdateManager(source, options: null, locator);
    }

    public bool IsInstalled => _manager.IsInstalled;

    public string Version => _manager.CurrentVersion?.ToString() ?? typeof(VelopackUpdater).Assembly.GetName().Version!.ToString(3);

    /// <summary>The folder or the address that was set when the app was built. Nothing changes it while it runs.</summary>
    public static string BuiltSource => typeof(VelopackUpdater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "UpdateSource").Value!;

    /// <summary>A repository over https; for rehearsals, a folder of this PC.</summary>
    public static IUpdateSource SourceFor(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            ? new ReleaseSource(source, new NoCookieDownloader())
            : Path.IsPathFullyQualified(source)
                ? new SimpleFileSource(new DirectoryInfo(source))
                : throw new InvalidOperationException("The source of updates has to be an https address or a folder.");

    public async Task<NewVersion?> CheckAsync(CancellationToken cancellationToken)
    {
        var found = await Task.Run(_manager.CheckForUpdatesAsync, cancellationToken).WaitAsync(cancellationToken);
        if (found is null || found.IsDowngrade)
        {
            return null;
        }

        var asset = found.TargetFullRelease;
        return new NewVersion(asset.Version.ToString(), asset.Size, asset.NotesMarkdown, found);
    }

    public async Task DownloadAsync(NewVersion version, Action<int> progress, CancellationToken cancellationToken)
    {
        var update = (UpdateInfo)version.Package!;
        try
        {
            // No folder to trust, so nothing can take the place of the app.
            if (_locator.PackagesDir is null)
            {
                throw new UpdateException(UpdateFailure.Replace);
            }

            // Room for the package and for what is taken out of it.
            if (_locator.PackagesDir is { } folder && !File.Exists(Path.Combine(folder, update.TargetFullRelease.FileName))
                && _freeSpace(folder) < version.Size * 2)
            {
                throw new UpdateException(UpdateFailure.Space);
            }

            await Task.Run(() => _manager.DownloadUpdatesAsync(update, progress, cancellationToken), cancellationToken);
        }
        catch (Exception exception) when (exception is not (UpdateException or OperationCanceledException))
        {
            _log.Write("Update.Download", exception);
            throw new UpdateException(
                exception switch
                {
                    ChecksumFailedException => UpdateFailure.Match,
                    IOException io when DiskFull.Contains(io.HResult) => UpdateFailure.Space,
                    UnauthorizedAccessException => UpdateFailure.Replace,
                    _ => UpdateFailure.Network,
                }, exception);
        }
    }

    public bool CanReplace()
    {
        // The AppImage on Linux, the folder of the installation on Windows.
        if (_locator.RootAppDir is not { } root || (Directory.Exists(root) ? root : Path.GetDirectoryName(root)) is not { } folder)
        {
            return false;
        }

        try
        {
            using var probe = new FileStream(
                Path.Combine(folder, $".gamesphere-{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
                FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write("Update.Folder", exception);
            return false;
        }
    }

    public void ApplyOnExit(NewVersion version, IReadOnlyList<string> restartArguments)
    {
        var asset = ((UpdateInfo)version.Package!).TargetFullRelease;
        try
        {
            CheckAgain(asset);
            _manager.WaitExitThenApplyUpdates(asset, silent: true, restart: true, [.. restartArguments]);
        }
        catch (Exception exception) when (exception is not UpdateException)
        {
            _log.Write("Update.Apply", exception);
            throw new UpdateException(UpdateFailure.Replace, exception);
        }
    }

    // The installer does not look at the hash, and the file can have changed since it was downloaded.
    private void CheckAgain(VelopackAsset asset)
    {
        var file = Path.Combine(_locator.PackagesDir!, asset.FileName);
        string hash;
        using (var content = File.OpenRead(file))
        {
            hash = Convert.ToHexString(SHA256.HashData(content));
        }

        if (!hash.Equals(asset.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new UpdateException(UpdateFailure.Match);
        }
    }
}
