namespace GameSphere_desktop.Updates;

/// <summary>A version that is newer than this one.</summary>
/// <param name="Size">What there is to download, in bytes.</param>
/// <param name="Notes">The notes of the package, as they came. See <see cref="ReleaseNotes"/>.</param>
/// <param name="Package">What the updater needs to download and install it.</param>
public sealed record NewVersion(string Version, long Size, string? Notes, object? Package = null);

public enum UpdateFailure
{
    /// <summary>No new version could be looked for.</summary>
    Search,
    /// <summary>The download did not arrive in full.</summary>
    Network,
    /// <summary>What arrived is not what was published.</summary>
    Match,
    Space,
    /// <summary>The file of the app cannot be replaced.</summary>
    Replace,
}

public sealed class UpdateException(UpdateFailure failure, Exception? inner = null) : Exception($"The update failed: {failure}.", inner)
{
    public UpdateFailure Failure { get; } = failure;
}

/// <summary>Where new versions come from and how one takes the place of this one.</summary>
public interface IUpdater
{
    /// <summary>False for a copy that was not installed, which never updates itself.</summary>
    bool IsInstalled { get; }

    /// <summary>The version that is running, such as 0.1.0.</summary>
    string Version { get; }

    /// <returns>Null when this is the newest. Never an older one.</returns>
    Task<NewVersion?> CheckAsync(CancellationToken cancellationToken);

    /// <param name="progress">From 0 to 100, in any thread.</param>
    /// <exception cref="UpdateException">Nothing changed in the app.</exception>
    Task DownloadAsync(NewVersion version, Action<int> progress, CancellationToken cancellationToken);

    /// <summary>The app can be replaced where it is.</summary>
    bool CanReplace();

    /// <summary>Waits for this app to close, installs what was downloaded and opens it again.</summary>
    /// <exception cref="UpdateException">The app must not close.</exception>
    void ApplyOnExit(NewVersion version, IReadOnlyList<string> restartArguments);
}
