using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <param name="Failure">Why it was not done, or null when it was.</param>
public sealed record ChangeOutcome<T>(T? Answer, ApiException? Failure);

/// <summary>
/// Sends the changes of the person to the site, one at a time for each game. Used in the thread of the window, where
/// <see cref="Changed"/> runs.
/// </summary>
public sealed class GameChanges(
    Func<IEditSite> site, Func<CancellationToken> link, Action<CancellationToken> refused, IErrorLog log)
{
    private readonly HashSet<int> _busy = [];

    /// <summary>A change started or ended.</summary>
    public event Action? Changed;

    public bool IsBusy(int gameId) => _busy.Contains(gameId);

    /// <summary>A change of some game is being saved.</summary>
    public bool IsAnyBusy => _busy.Count > 0;

    /// <returns>
    /// Null when nothing is to be said: another change of the game runs, or the account left meanwhile.
    /// </returns>
    public async Task<ChangeOutcome<T>?> RunAsync<T>(int gameId, Func<IEditSite, CancellationToken, Task<T>> send)
    {
        var made = link();
        if (made.IsCancellationRequested || !_busy.Add(gameId))
        {
            return null;
        }

        Changed?.Invoke();
        try
        {
            var edit = site();
            var answer = await Task.Run(() => send(edit, made), made);
            return made.IsCancellationRequested ? null : new ChangeOutcome<T>(answer, null);
        }
        catch (ApiException exception)
        {
            if (made.IsCancellationRequested)
            {
                return null;
            }

            log.Write("GameChanges", exception);
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                refused(made);
                return null;
            }

            return new ChangeOutcome<T>(default, exception);
        }
        catch (OperationCanceledException) when (made.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _busy.Remove(gameId);
            Changed?.Invoke();
        }
    }

    /// <summary>Reads for a game, without holding its changes.</summary>
    public async Task<T?> ReadAsync<T>(Func<IEditSite, CancellationToken, Task<T>> read)
        where T : class
    {
        var made = link();
        if (made.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            var edit = site();
            var answer = await Task.Run(() => read(edit, made), made);
            return made.IsCancellationRequested ? null : answer;
        }
        catch (ApiException exception)
        {
            if (!made.IsCancellationRequested)
            {
                log.Write("GameChanges.Read", exception);
                if (exception.Kind == ApiFailure.Unauthorized)
                {
                    refused(made);
                }
            }

            return null;
        }
        catch (OperationCanceledException) when (made.IsCancellationRequested)
        {
            return null;
        }
    }
}
