using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

public enum PairingOutcome
{
    Linked,
    /// <summary>Refused or already used, before its time ended. The server does not say which.</summary>
    NoLongerValid,
    /// <summary>Its time ended.</summary>
    Expired,
    /// <summary>The account already has as many PCs as it can.</summary>
    Limited,
    /// <summary>The system could not keep the key, so the PC was unlinked.</summary>
    KeyNotSaved,
}

/// <summary>What the person compares with the site. Its text form leaves the code out.</summary>
/// <param name="Page">The page that asks for the confirmation.</param>
public sealed record PairingCode(string Code, Uri Page, DateTimeOffset ExpiresAt)
{
    public override string ToString() => nameof(PairingCode);
}

/// <summary>Links this PC to an account with a code that the person confirms on the site.</summary>
public sealed class Pairing(
    GameSphereApi api, DeviceKey key, LocalState state, Func<Uri, Task> openBrowser, TimeProvider clock, IErrorLog log)
{
    private static readonly TimeSpan ShortestInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestLife = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);

    /// <exception cref="ApiException">The code could not be asked for.</exception>
    public async Task<PairingOutcome> RunAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken)
    {
        var started = await api.StartPairingAsync(pcName, OperatingSystem.IsWindows() ? "windows" : "linux", cancellationToken);
        var interval = Clamp(TimeSpan.FromSeconds(started.IntervalSeconds), ShortestInterval, LongestInterval);
        var end = clock.GetUtcNow() + Clamp(TimeSpan.FromSeconds(started.ExpiresInSeconds), TimeSpan.Zero, LongestLife);
        var page = new Uri($"{api.Address}/profile/pc#code={started.UserCode}");
        show(new PairingCode(started.UserCode, page, end));
        await OpenAsync(page);

        var wait = interval;
        while (true)
        {
            var left = end - clock.GetUtcNow();
            if (left > TimeSpan.Zero)
            {
                await Task.Delay(wait < left ? wait : left, clock, cancellationToken);
            }

            if (clock.GetUtcNow() >= end)
            {
                return PairingOutcome.Expired;
            }

            wait = interval;
            try
            {
                return await KeepAsync(await api.TakeTokenAsync(started.DeviceCode, cancellationToken));
            }
            catch (ApiException exception) when (exception.Code == "pairing_pending")
            {
                // The person did not decide yet.
            }
            catch (ApiException exception) when (exception.Code == "pairing_expired")
            {
                return clock.GetUtcNow() >= end ? PairingOutcome.Expired : PairingOutcome.NoLongerValid;
            }
            catch (ApiException exception) when (exception.Code == "device_limit")
            {
                return PairingOutcome.Limited;
            }
            catch (ApiException exception) when (exception.Kind is ApiFailure.Offline or ApiFailure.Limited or ApiFailure.Server)
            {
                log.Write("Pairing.Token", exception);
                wait = Clamp(exception.RetryAfter ?? interval, interval, LongestWait);
            }
        }
    }

    // Cannot be cancelled: the server already created the PC and does not give the key again.
    private async Task<PairingOutcome> KeepAsync(string token)
    {
        try
        {
            await key.SaveAsync(token);
        }
        catch (KeyStoreException exception)
        {
            log.Write("Pairing.Save", exception);
            await UnlinkAsync(token);
            return PairingOutcome.KeyNotSaved;
        }

        // The account can be another one.
        state.ForgetLibrary();
        state.Save();
        return PairingOutcome.Linked;
    }

    private async Task UnlinkAsync(string token)
    {
        try
        {
            await api.UnlinkAsync(token, CancellationToken.None);
        }
        catch (ApiException exception)
        {
            // The PC stays in the list of the site, where the person can unlink it.
            log.Write("Pairing.Unlink", exception);
        }
    }

    private async Task OpenAsync(Uri page)
    {
        try
        {
            await openBrowser(page);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The code is on the screen and can be typed on the site.
            log.Write("Pairing.Browser", exception);
        }
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan least, TimeSpan most) => value < least ? least : value > most ? most : value;
}
