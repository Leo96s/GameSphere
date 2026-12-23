namespace GameSphere_desktop.Storage;

/// <summary>A file that only its owner can read, for a Linux without a secret service.</summary>
public sealed class FileKeyStore(DataFolder folder) : IKeyStore
{
    private readonly KeyFile _file = new(folder);

    public Task<string?> ReadAsync() => Task.FromResult(_file.Read() is { } content ? KeyFile.Text.GetString(content) : null);

    public Task SaveAsync(string key)
    {
        _file.Write(KeyFile.Text.GetBytes(key));
        return Task.CompletedTask;
    }

    public Task DeleteAsync()
    {
        _file.Delete();
        return Task.CompletedTask;
    }
}
