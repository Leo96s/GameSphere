namespace GameSphere_backend.Features.Saves;

/// <summary>Keeps the content of the saves under a generated key.</summary>
public interface ISaveStorage
{
    Task WriteAsync(Guid key, Stream content, CancellationToken cancellationToken);

    /// <returns>The content, or null when it does not exist.</returns>
    Stream? OpenRead(Guid key);

    /// <summary>Deleting a key that does not exist is not an error, so a failed deletion can be repeated.</summary>
    void Delete(Guid key);
}
