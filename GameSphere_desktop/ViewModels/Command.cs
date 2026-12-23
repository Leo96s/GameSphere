using System.Windows.Input;

namespace GameSphere_desktop.ViewModels;

/// <summary>An action of a button.</summary>
public sealed class Command(Action run, Func<bool>? canRun = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canRun?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            run();
        }
    }

    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>An action that takes time and cannot start again before it ends.</summary>
public sealed class AsyncCommand(Func<Task> run, Func<bool>? canRun = null) : ICommand
{
    private bool _isRunning;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isRunning && (canRun?.Invoke() ?? true);

    // An error reaches the handler of the application, which notes it.
    public async void Execute(object? parameter) => await RunAsync();

    public async Task RunAsync()
    {
        if (!CanExecute(null))
        {
            return;
        }

        _isRunning = true;
        Refresh();
        try
        {
            await run();
        }
        finally
        {
            _isRunning = false;
            Refresh();
        }
    }

    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
