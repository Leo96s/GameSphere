namespace GameSphere_desktop.ViewModels;

/// <summary>An image that is only fetched when it is about to be shown.</summary>
public sealed class CoverViewModel : ObservableObject
{
    private readonly Func<Task<string?>>? _bring;
    private bool _isAsked;
    private bool _hasFailed;
    private string? _path;

    public CoverViewModel(AppSession session, string? url)
        : this(url is null ? null : () => session.GetCoverAsync(url))
    {
    }

    /// <param name="bring">Gives the file, or null when there is no image.</param>
    public CoverViewModel(Func<Task<string?>>? bring) => _bring = bring;

    public bool HasUrl => _bring is not null;

    /// <summary>The file, or null while there is none.</summary>
    public string? Path
    {
        get
        {
            if (!_isAsked && _bring is not null)
            {
                _isAsked = true;
                Load(_bring);
            }

            return _path;
        }
    }

    /// <summary>Lets an image that could not be brought be asked for again, when it is next shown.</summary>
    public void Retry()
    {
        if (_hasFailed)
        {
            (_hasFailed, _isAsked) = (false, false);
            Raise(nameof(Path));
        }
    }

    private async void Load(Func<Task<string?>> bring)
    {
        try
        {
            _path = await bring();
            _hasFailed = _path is null;
            Raise(nameof(Path));
        }
        catch (OperationCanceledException)
        {
            // The app is closing, or the account left.
            (_path, _hasFailed) = (null, true);
        }
    }
}
