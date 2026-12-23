using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace GameSphere_desktop.Storage;

/// <summary>A file that Windows encrypts for the current user.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiKeyStore(DataFolder folder) : IKeyStore
{
    private readonly KeyFile _file = new(folder);

    public Task<string?> ReadAsync()
    {
        if (_file.Read() is not { } content)
        {
            return Task.FromResult<string?>(null);
        }

        try
        {
            return Task.FromResult<string?>(
                KeyFile.Text.GetString(ProtectedData.Unprotect(content, optionalEntropy: null, DataProtectionScope.CurrentUser)));
        }
        catch (CryptographicException exception)
        {
            throw new KeyStoreException("Windows could not decrypt the key.", exception);
        }
    }

    public Task SaveAsync(string key)
    {
        try
        {
            _file.Write(ProtectedData.Protect(KeyFile.Text.GetBytes(key), optionalEntropy: null, DataProtectionScope.CurrentUser));
            return Task.CompletedTask;
        }
        catch (CryptographicException exception)
        {
            throw new KeyStoreException("Windows could not encrypt the key.", exception);
        }
    }

    public Task DeleteAsync()
    {
        _file.Delete();
        return Task.CompletedTask;
    }
}
