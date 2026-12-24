namespace GameSphere_desktop.ViewModels;

/// <summary>A question or a warning over the window.</summary>
/// <param name="cancel">Null when there is nothing to refuse.</param>
public sealed class DialogViewModel(Func<string> title, Func<string> body, Func<string> confirm, Func<string>? cancel, Func<Task> run)
    : ObservableObject
{
    public string Title => title();

    public string Body => body();

    /// <summary>What matters most, above the rest. Null when there is none.</summary>
    public Func<string>? LeadText { get; init; }

    public string? Lead => LeadText?.Invoke();

    /// <summary>The button that accepts shows that it deletes.</summary>
    public bool IsDelete { get; init; }

    public string ConfirmText => confirm();

    public string? CancelText => cancel?.Invoke();

    public bool CanCancel => cancel is not null;

    /// <summary>What it does cannot be undone here.</summary>
    public bool IsDangerous { get; init; }

    public Task RunAsync() => run();

    public void RefreshTexts() => RaiseAll();
}
