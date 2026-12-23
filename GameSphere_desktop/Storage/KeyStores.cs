namespace GameSphere_desktop.Storage;

public static class KeyStores
{
    /// <summary>The safest store of this system.</summary>
    public static IKeyStore Create(DataFolder folder, IErrorLog log) => OperatingSystem.IsWindows()
        ? new DpapiKeyStore(folder)
        : new FallbackKeyStore(new SecretServiceKeyStore(), new FileKeyStore(folder), log);
}

/// <summary>The system has no secret service. Any other failure of the service is a plain <see cref="KeyStoreException"/>.</summary>
public sealed class SecretServiceMissingException(Exception? innerException = null)
    : KeyStoreException("There is no secret service.", innerException);

/// <summary>Uses the file only when there is no secret service, never because the service refused.</summary>
public sealed class FallbackKeyStore(IKeyStore service, IKeyStore file, IErrorLog log) : IKeyStore
{
    /// <summary>A key in the file is from when there was no service, and newer than what the service may have.</summary>
    public async Task<string?> ReadAsync()
    {
        KeyStoreException? unreadable = null;
        try
        {
            if (await file.ReadAsync() is { Length: > 0 } key)
            {
                await MoveToServiceAsync(key);
                return key;
            }
        }
        catch (KeyStoreException exception)
        {
            log.Write("KeyStore.ReadFile", exception);
            unreadable = exception;
        }

        // Without a key in the service, the one that could not be read may be the right one.
        return await ReadServiceAsync() ?? (unreadable is null ? null : throw unreadable);
    }

    public async Task SaveAsync(string key)
    {
        try
        {
            await service.SaveAsync(key);
        }
        catch (SecretServiceMissingException exception)
        {
            log.Write("KeyStore.Save", exception);
            await file.SaveAsync(key);
            return;
        }

        // An older key may be there from when the service did not exist.
        await file.DeleteAsync();
    }

    public async Task DeleteAsync()
    {
        await file.DeleteAsync();
        try
        {
            await service.DeleteAsync();
        }
        catch (SecretServiceMissingException exception)
        {
            log.Write("KeyStore.Delete", exception);
        }
    }

    private async Task MoveToServiceAsync(string key)
    {
        try
        {
            await service.SaveAsync(key);
            await file.DeleteAsync();
        }
        catch (KeyStoreException exception)
        {
            // The key still works, and the next start tries again.
            log.Write("KeyStore.Move", exception);
        }
    }

    private async Task<string?> ReadServiceAsync()
    {
        try
        {
            return await service.ReadAsync();
        }
        catch (SecretServiceMissingException exception)
        {
            log.Write("KeyStore.Read", exception);
            return null;
        }
    }
}
