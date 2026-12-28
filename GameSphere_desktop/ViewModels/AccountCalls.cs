using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>Asks the site about the account, as <see cref="GameChanges"/> does for a game. Used in the thread of the window.</summary>
public sealed class AccountCalls(
    Func<IAccountSite> site, Func<CancellationToken> link, Action<CancellationToken> refused, IErrorLog log)
{
    /// <returns>Null when nothing is to be said: the account left meanwhile.</returns>
    public async Task<ChangeOutcome<T>?> RunAsync<T>(Func<IAccountSite, CancellationToken, Task<T>> send)
    {
        var made = link();
        if (made.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            var account = site();
            var answer = await Task.Run(() => send(account, made), made);
            return made.IsCancellationRequested ? null : new ChangeOutcome<T>(answer, null);
        }
        catch (ApiException exception)
        {
            if (made.IsCancellationRequested)
            {
                return null;
            }

            log.Write("AccountCalls", exception);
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
    }
}
