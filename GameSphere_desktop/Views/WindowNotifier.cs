using Avalonia.Threading;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

/// <summary>The notices of Windows, while the app has no installer to use those of the system.</summary>
/// <param name="open">The person chose the button of the notice.</param>
public sealed class WindowNotifier(
    Texts texts, TimeProvider clock, Action<Notice> open, Func<string, Task<string?>>? bring = null) : INotifier
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(10);

    /// <summary>The window that has just appeared.</summary>
    public event Action<NoticeWindow>? Shown;

    public async Task ShowAsync(Notice notice, CancellationToken close)
    {
        close.ThrowIfCancellationRequested();
        var window = new NoticeWindow();
        var closed = new TaskCompletionSource();
        window.DataContext = new NoticeViewModel(
            notice, texts, () =>
            {
                window.Close();
                open(notice);
            }, window.Close, bring);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        Shown?.Invoke(window);
        using var timer = clock.CreateTimer(_ => Dispatcher.UIThread.Post(window.Close), null, Duration, Timeout.InfiniteTimeSpan);
        using var taken = close.Register(() => Dispatcher.UIThread.Post(window.Close));
        await closed.Task;
    }
}
