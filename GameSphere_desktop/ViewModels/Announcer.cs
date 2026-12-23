namespace GameSphere_desktop.ViewModels;

/// <summary>A short message at the bottom of the window, which goes away by itself.</summary>
public sealed class Announcer(TimeProvider clock, Action<Action> onUi) : ObservableObject, IDisposable
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(6);
    private ITimer? _timer;
    private string? _text;

    public string? Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    public void Say(string text)
    {
        _timer?.Dispose();
        Text = text;
        ITimer? timer = null;
        timer = clock.CreateTimer(_ => onUi(() =>
        {
            // Otherwise a late one would hide the next message.
            if (_timer == timer)
            {
                Text = null;
            }
        }), null, Duration, Timeout.InfiniteTimeSpan);
        _timer = timer;
    }

    public void Dispose() => _timer?.Dispose();
}
