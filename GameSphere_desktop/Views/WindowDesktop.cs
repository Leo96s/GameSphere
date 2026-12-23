using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

/// <summary>The real window and the real system.</summary>
internal sealed class WindowDesktop(Window window) : IDesktop
{
    public async Task OpenAsync(Uri page)
    {
        // Nothing else may open, whatever the address in the settings.
        if ((page.Scheme != Uri.UriSchemeHttps && page.Scheme != Uri.UriSchemeHttp) || !await window.Launcher.LaunchUriAsync(page))
        {
            throw new IOException("The browser did not open.");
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

    public void HideWindow() => window.Hide();

    public void MinimiseWindow() => window.WindowState = WindowState.Minimized;
}
