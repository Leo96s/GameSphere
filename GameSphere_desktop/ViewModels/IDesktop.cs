namespace GameSphere_desktop.ViewModels;

/// <summary>What the app asks of the window and of the system.</summary>
public interface IDesktop
{
    /// <exception cref="IOException">No browser opened.</exception>
    Task OpenAsync(Uri page);

    Task CopyAsync(string text);

    /// <summary>Shows a folder in the file manager.</summary>
    /// <exception cref="IOException">The folder is gone, or nothing showed it.</exception>
    Task OpenFolderAsync(string path);

    /// <summary>The folder that the person chose, or null.</summary>
    Task<string?> PickFolderAsync(string title);

    /// <summary>The file that the person chose, or null.</summary>
    Task<string?> PickFileAsync(string title);

    /// <summary>Where the person wants to keep a file, or null.</summary>
    Task<string?> SaveFileAsync(string title, string suggestedName);

    void HideWindow();

    void MinimiseWindow();

    /// <summary>The person is not looking at the window: it is in the tray or minimised.</summary>
    bool IsWindowHidden { get; }

    /// <summary>Puts the window in front of the person.</summary>
    void ShowWindow();

    /// <summary>Closes the app as "Quit" in the tray does.</summary>
    void Quit();
}
