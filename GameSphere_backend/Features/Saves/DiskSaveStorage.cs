using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Saves;

/// <summary>Stores the saves in a private folder, named only by their key.</summary>
public sealed class DiskSaveStorage(IOptions<SaveOptions> options) : ISaveStorage
{
    private readonly string _root = Path.GetFullPath(options.Value.StoragePath);

    public async Task WriteAsync(Guid key, Stream content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await content.CopyToAsync(file, cancellationToken);
        }
        catch
        {
            Delete(key);
            throw;
        }
    }

    public Stream? OpenRead(Guid key)
    {
        var path = PathOf(key);
        return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
    }

    public void Delete(Guid key)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string PathOf(Guid key)
    {
        var name = key.ToString("N");
        return Path.Combine(_root, name[..2], name);
    }
}
