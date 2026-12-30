using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

/// <summary>The real window and the real system.</summary>
internal sealed class WindowDesktop(Window window, Action quit) : IDesktop
{
    public bool IsWindowHidden => !window.IsVisible || window.WindowState == WindowState.Minimized;

    public void Quit() => quit();

    public void ShowWindow()
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    public async Task OpenAsync(Uri page)
    {
        // Nothing else may open, whatever the address in the settings.
        if ((page.Scheme != Uri.UriSchemeHttps && page.Scheme != Uri.UriSchemeHttp) || !await window.Launcher.LaunchUriAsync(page))
        {
            throw new IOException("The browser did not open.");
        }
    }

    public async Task OpenFolderAsync(string path)
    {
        // Only a folder: the system would run a program.
        if (!Directory.Exists(path) || !await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)))
        {
            throw new IOException("The folder did not open.");
        }
    }

    public async Task CopyAsync(string text)
    {
        if (window.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickFileAsync(string title)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName)
    {
        var file = await window.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestedName, ShowOverwritePrompt = true });
        return file?.TryGetLocalPath();
    }

    public void HideWindow() => window.Hide();

    public void MinimiseWindow() => window.WindowState = WindowState.Minimized;
}
