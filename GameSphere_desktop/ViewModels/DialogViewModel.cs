namespace GameSphere_desktop.ViewModels;

/// <summary>A question or a warning over the window.</summary>
/// <param name="cancel">Null when there is nothing to refuse.</param>
public sealed class DialogViewModel(Func<string> title, Func<string> body, Func<string> confirm, Func<string>? cancel, Func<Task> run)
    : ObservableObject
{
    private bool _isBusy;
    private Func<string>? _error;

    public string Title => title();

    public string Body => body();

    public bool HasBody => Body.Length > 0;

    /// <summary>What matters most, above the rest. Null when there is none.</summary>
    public Func<string>? LeadText { get; init; }

    public string? Lead => LeadText?.Invoke();

    /// <summary>Short sentences, below the body.</summary>
    public IReadOnlyList<Func<string>> FactTexts { get; init; } = [];

    public IReadOnlyList<string> Facts => [.. FactTexts.Select(fact => fact())];

    /// <summary>
    /// For what can fail: the question stays while it runs, and after it when it returns why it could not be done.
    /// </summary>
    public Func<Task<Func<string>?>>? Attempt { get; init; }

    /// <summary>Runs after an <see cref="Attempt"/> that was done, with the question already gone.</summary>
    public Func<Task>? Then { get; init; }

    /// <summary>Runs when the person refuses, with the button or with Escape.</summary>
    public Action? Cancelled { get; init; }

    public Func<string>? BusyText { get; init; }

    public Func<string>? RetryText { get; init; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                RaiseAll();
            }
        }
    }

    public bool IsReady => !IsBusy;

    /// <summary>Why it cannot be accepted now.</summary>
    public Func<bool>? IsBlocked { get; init; }

    public bool CanConfirm => !IsBusy && IsBlocked?.Invoke() != true;

    public string? Error => _error?.Invoke();

    public bool HasError => _error is not null;

    /// <summary>The button that accepts shows that it deletes.</summary>
    public bool IsDelete { get; init; }

    public string ConfirmText => IsBusy && BusyText is not null ? BusyText() : HasError && RetryText is not null ? RetryText() : confirm();

    public string? CancelText => cancel?.Invoke();

    public bool CanCancel => cancel is not null;

    /// <summary>What it does cannot be undone here.</summary>
    public bool IsDangerous { get; init; }

    public Task RunAsync() => run();

    /// <returns>True when it was done, and the question can go.</returns>
    public async Task<bool> TryAsync()
    {
        _error = null;
        IsBusy = true;
        try
        {
            _error = await Attempt!();
        }
        finally
        {
            IsBusy = false;
            RaiseAll();
        }

        return _error is null;
    }

    public void RefreshTexts() => RaiseAll();
}
