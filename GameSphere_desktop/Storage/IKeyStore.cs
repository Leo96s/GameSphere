namespace GameSphere_desktop.Storage;

/// <summary>Keeps one secret text of the app. Every failure is a <see cref="KeyStoreException"/>.</summary>
public interface IKeyStore
{
    Task<string?> ReadAsync();

    Task SaveAsync(string key);

    Task DeleteAsync();
}

/// <summary>The key could not be read, saved or deleted. The message never has the key.</summary>
public class KeyStoreException(string message, Exception? innerException = null) : Exception(message, innerException);
