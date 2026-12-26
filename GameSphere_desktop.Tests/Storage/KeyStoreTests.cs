using GameSphere_desktop.Storage;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Storage;

/// <summary>Criterion 106 and risk A1. Never uses the keyring of this PC.</summary>
public sealed class KeyStoreTests : IDisposable
{
    private const string Key = "http://localhost:8080 gsd_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly TemporaryData _data = new();
    private readonly MemoryKeyStore _service = new();
    private readonly MemoryKeyStore _file = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _data.Dispose();

    private FallbackKeyStore Fallback() => new(_service, _file, _log);

    [Fact]
    public async Task The_file_keeps_replaces_and_deletes_the_key()
    {
        var store = new FileKeyStore(_data.Folder);

        Assert.Null(await store.ReadAsync());
        await store.DeleteAsync();
        await store.SaveAsync("old");
        await store.SaveAsync(Key);
        Assert.Equal(Key, await new FileKeyStore(_data.Folder).ReadAsync());
        Assert.Single(_data.Files);
        await store.DeleteAsync();

        Assert.Null(await store.ReadAsync());
        Assert.Empty(_data.Files);
    }

    [Fact]
    public async Task The_folder_of_a_test_is_deleted_once_a_late_write_ends()
    {
        var data = new TemporaryData();
        var path = data.Folder.Path;
        var folder = Directory.CreateDirectory(data.Folder.FilePath("inside")).FullName;
        var file = new FileStream(Path.Combine(folder, "late.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (!OperatingSystem.IsWindows())
        {
            // Linux deletes a file in use, so there it is the folder that refuses.
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        var write = Task.Run(async () =>
        {
            await Task.Delay(100);
            await file.DisposeAsync();
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, Private | UnixFileMode.UserExecute);
            }
        }, TestContext.Current.CancellationToken);
        data.Dispose();
        await write;

        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task On_linux_only_the_owner_can_open_the_file_and_the_folder()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix permissions.");
            return;
        }

        var store = new FileKeyStore(_data.Folder);
        await store.SaveAsync("old");
        var file = Assert.Single(_data.Files);
        Assert.Equal(Private, File.GetUnixFileMode(file));
        // Opened by hand to everyone: the next save closes it.
        File.SetUnixFileMode(file, Private | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        await store.SaveAsync(Key);

        Assert.Equal(Private, File.GetUnixFileMode(file));
        Assert.Equal(Private | UnixFileMode.UserExecute, File.GetUnixFileMode(_data.Folder.Path));
    }

    [Fact]
    public void On_linux_a_folder_open_to_others_is_closed()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix permissions.");
            return;
        }

        var path = Directory.CreateDirectory(_data.Folder.FilePath("open")).FullName;
        File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);

        Assert.Equal(path, new DataFolder(path).Path);

        Assert.Equal(Private | UnixFileMode.UserExecute, File.GetUnixFileMode(path));
    }

    [Fact]
    public async Task A_file_that_cannot_be_used_is_a_failure_without_the_key()
    {
        var store = new FileKeyStore(_data.Folder);
        // A folder in the place of the file.
        Directory.CreateDirectory(_data.Folder.FilePath("device.key"));

        var failures = new[]
        {
            await Assert.ThrowsAsync<KeyStoreException>(store.ReadAsync),
            await Assert.ThrowsAsync<KeyStoreException>(() => store.SaveAsync(Key)),
            await Assert.ThrowsAsync<KeyStoreException>(store.DeleteAsync),
        };

        Assert.All(failures, failure => Assert.DoesNotContain("gsd_", failure.ToString()));
        Assert.Empty(_data.Files);
    }

    [Fact]
    public async Task With_a_secret_service_the_file_is_not_used()
    {
        _file.Saved = "from before the service existed";

        await Fallback().SaveAsync(Key);

        Assert.Equal((Key, null), (_service.Saved, _file.Saved));
        Assert.Equal(Key, await Fallback().ReadAsync());
        await Fallback().DeleteAsync();
        Assert.Null(_service.Saved);
    }

    [Fact]
    public async Task Without_a_secret_service_the_file_is_used()
    {
        _service.OnRead = _service.OnSave = _service.OnDelete = new SecretServiceMissingException();

        await Fallback().SaveAsync(Key);
        Assert.Equal(Key, _file.Saved);
        Assert.Equal(Key, await Fallback().ReadAsync());
        await Fallback().DeleteAsync();

        Assert.Null(_file.Saved);
        Assert.All(_log.Entries, entry => Assert.DoesNotContain("gsd_", entry.Error.ToString()));
    }

    [Fact]
    public async Task A_service_that_refuses_is_not_replaced_by_the_file()
    {
        _service.OnRead = _service.OnSave = new KeyStoreException("The person refused.");

        await Assert.ThrowsAsync<KeyStoreException>(() => Fallback().SaveAsync(Key));
        Assert.Equal((null, 0), (_file.Saved, _file.Calls));

        await Assert.ThrowsAsync<KeyStoreException>(() => Fallback().ReadAsync());
        Assert.Null(_file.Saved);
    }

    [Fact]
    public async Task A_key_in_the_file_moves_to_the_service_once_there_is_one()
    {
        _file.Saved = Key;
        _service.Saved = "older";

        Assert.Equal(Key, await Fallback().ReadAsync());

        Assert.Equal((Key, null), (_service.Saved, _file.Saved));
        Assert.Equal(Key, await Fallback().ReadAsync());
        Assert.Empty(_log.Entries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_key_that_cannot_move_is_still_used(bool isSaved)
    {
        _file.Saved = Key;
        var failure = new KeyStoreException("Refused.");
        _service.OnSave = isSaved ? null : failure;
        _file.OnDelete = isSaved ? failure : null;

        Assert.Equal(Key, await Fallback().ReadAsync());

        Assert.Equal(Key, _file.Saved);
        Assert.Same(failure, Assert.Single(_log.Entries).Error);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_does_not_hide_the_key_of_the_service()
    {
        _file.OnRead = new KeyStoreException("Damaged.");
        _service.Saved = Key;
        Assert.Equal(Key, await Fallback().ReadAsync());

        // Not the same as having no key.
        _service.Saved = null;
        await Assert.ThrowsAsync<KeyStoreException>(() => Fallback().ReadAsync());
    }

    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    [InlineData("a\0b")]
    public async Task The_secret_service_never_gets_more_than_one_line(string key)
    {
        // Refused before the service is called, so the keyring of this PC is not used.
        var failure = await Assert.ThrowsAsync<KeyStoreException>(() => new SecretServiceKeyStore("gamesphere-tests").SaveAsync(key));

        Assert.IsNotType<SecretServiceMissingException>(failure);
        Assert.Null(failure.InnerException);
    }

    [Fact]
    public async Task On_windows_the_file_is_encrypted_for_the_user()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI only exists on Windows.");
            return;
        }

        var store = new DpapiKeyStore(_data.Folder);
        Assert.Null(await store.ReadAsync());

        await store.SaveAsync(Key);

        Assert.Equal(Key, await new DpapiKeyStore(_data.Folder).ReadAsync());
        Assert.Empty(_data.FilesWith("gsd_"));
        await File.WriteAllTextAsync(Assert.Single(_data.Files), "damaged", TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<KeyStoreException>(store.ReadAsync);
        await store.DeleteAsync();
        Assert.Empty(_data.Files);
    }
}
