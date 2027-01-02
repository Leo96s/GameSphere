using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

/// <summary>The real window and the real system.</summary>
/// <param name="launch">How a page is opened from a window: the launcher of the system unless a test gives another.</param>
public sealed class WindowDesktop(WindowKeeper keeper, Action quit, Func<Window, Uri, Task<bool>>? launch = null) : IDesktop
{
    private readonly Dispatcher _dispatcher = Dispatcher.UIThread;
    private readonly Func<Window, Uri, Task<bool>> _launch = launch ?? ((window, page) => window.Launcher.LaunchUriAsync(page));

    public bool IsWindowHidden => keeper.Window is not { IsVisible: true } window || window.WindowState == WindowState.Minimized;

    public void Quit() => quit();

    public void ShowWindow() => keeper.Show();

    public async Task OpenAsync(Uri page)
    {
        // Nothing else may open, whatever the address in the settings.
        if ((page.Scheme != Uri.UriSchemeHttps && page.Scheme != Uri.UriSchemeHttp) || !await LaunchAsync(page))
        {
            throw new IOException("The browser did not open.");
        }
    }

    public async Task OpenFolderAsync(string path)
    {
        // Only a folder: the system would run a program.
        if (!Directory.Exists(path) || keeper.Window is not { } window
            || !await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)))
        {
            throw new IOException("The folder did not open.");
        }
    }

    public async Task CopyAsync(string text)
    {
        if (keeper.Window?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    // Folders and files are only asked for from a button of the window.
    public async Task<string?> PickFolderAsync(string title)
    {
        if (keeper.Window is not { } window)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickFileAsync(string title)
    {
        if (keeper.Window is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName)
    {
        if (keeper.Window is not { } window)
        {
            return null;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestedName, ShowOverwritePrompt = true });
        return file?.TryGetLocalPath();
    }

    public void HideWindow() => keeper.Release();

    public void MinimiseWindow()
    {
        if (keeper.Window is { } window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    // Asked for from any thread, and a window is only made in its own.
    private Task<bool> LaunchAsync(Uri page) => _dispatcher.CheckAccess()
        ? LaunchHereAsync(page)
        : _dispatcher.InvokeAsync(() => LaunchHereAsync(page));

    // The tray opens pages too, with no window: one that is never shown serves to ask the system.
    private async Task<bool> LaunchHereAsync(Uri page)
    {
        try
        {
            if (keeper.Window is { } window)
            {
                return await _launch(window, page);
            }

            var unseen = new Window();
            try
            {
                return await _launch(unseen, page);
            }
            finally
            {
                unseen.Close();
            }
        }
        catch (Exception exception)
        {
            throw new IOException("The browser did not open.", exception);
        }
    }
}
