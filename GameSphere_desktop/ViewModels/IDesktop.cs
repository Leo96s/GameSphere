namespace GameSphere_desktop.ViewModels;

/// <summary>What the app asks of the window and of the system.</summary>
public interface IDesktop
{
    /// <exception cref="IOException">No browser opened.</exception>
    Task OpenAsync(Uri page);

    Task CopyAsync(string text);

    /// <summary>The folder that the person chose, or null.</summary>
    Task<string?> PickFolderAsync(string title);

    /// <summary>The file that the person chose, or null.</summary>
    Task<string?> PickFileAsync(string title);

    void HideWindow();

    void MinimiseWindow();
}
