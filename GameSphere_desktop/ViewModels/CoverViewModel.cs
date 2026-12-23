namespace GameSphere_desktop.ViewModels;

/// <summary>A cover that is only fetched when it is about to be shown.</summary>
public sealed class CoverViewModel(AppSession session, string? url) : ObservableObject
{
    private bool _isAsked;
    private string? _path;

    /// <summary>The file, or null while there is none.</summary>
    public string? Path
    {
        get
        {
            if (!_isAsked && url is not null)
            {
                _isAsked = true;
                Load(url);
            }

            return _path;
        }
    }

    private async void Load(string address)
    {
        try
        {
            _path = await session.GetCoverAsync(address);
            Raise(nameof(Path));
        }
        catch (OperationCanceledException)
        {
            // The app is closing.
            _path = null;
        }
    }
}
