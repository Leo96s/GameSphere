using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Criterion 106: the key goes only to the address it belongs to.</summary>
public sealed class DeviceKeyTests
{
    private const string Key = "gsd_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private readonly MemoryKeyStore _store = new();

    private static ServerAddress Address(string text) => ServerAddress.TryParse(text, out var address) ? address : throw new ArgumentException(text);

    [Fact]
    public async Task A_saved_key_is_read_again_for_the_same_address()
    {
        await new DeviceKey(_store, Address("https://games.example.com")).SaveAsync(Key);

        var key = new DeviceKey(_store, Address("HTTPS://games.example.com:443/"));

        Assert.Null(key.Current);
        Assert.Equal(Key, await key.LoadAsync());
        Assert.Equal(Key, key.Current);
    }

    [Theory]
    [InlineData("https://evil.example.com")]
    [InlineData("https://games.example.com:8443")]
    [InlineData("http://localhost:8080")]
    public async Task A_key_is_not_used_for_another_address(string other)
    {
        await new DeviceKey(_store, Address("https://games.example.com")).SaveAsync(Key);
        var key = new DeviceKey(_store, Address(other));

        Assert.Null(await key.LoadAsync());
        Assert.Null(key.Current);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Key)]
    [InlineData("http://localhost:8080\n")]
    [InlineData("http://localhost:8080\ngsd_a b")]
    [InlineData("http://localhost:8080\ngsd_a\nmore")]
    [InlineData("http://localhost:8080 ")]
    [InlineData("http://localhost:8080 gsd_a more")]
    public async Task What_is_not_a_key_is_not_used(string saved)
    {
        _store.Saved = saved;

        Assert.Null(await new DeviceKey(_store, ServerAddress.Default).LoadAsync());
    }

    [Fact]
    public async Task What_is_saved_has_one_line()
    {
        // A keyring without a password is a text file, and a second line makes the system refuse all of it.
        await new DeviceKey(_store, ServerAddress.Default).SaveAsync(Key);

        Assert.DoesNotContain(_store.Saved!, char.IsControl);
    }

    [Fact]
    public async Task A_key_saved_in_two_lines_is_used_and_saved_again_in_one()
    {
        _store.Saved = $"http://localhost:8080\n{Key}";

        Assert.Equal(Key, await new DeviceKey(_store, ServerAddress.Default).LoadAsync());

        Assert.DoesNotContain(_store.Saved, char.IsControl);
        Assert.Equal(Key, await new DeviceKey(_store, ServerAddress.Default).LoadAsync());
    }

    [Fact]
    public async Task A_key_in_two_lines_of_another_address_stays_as_it_is()
    {
        var saved = $"https://games.example.com\n{Key}";
        _store.Saved = saved;

        Assert.Null(await new DeviceKey(_store, ServerAddress.Default).LoadAsync());

        Assert.Equal(saved, _store.Saved);
    }

    [Fact]
    public async Task A_key_in_two_lines_still_works_when_it_cannot_be_saved_again()
    {
        var log = new MemoryLog();
        var failure = new KeyStoreException("Refused.");
        _store.Saved = $"http://localhost:8080\n{Key}";
        _store.OnSave = failure;

        Assert.Equal(Key, await new DeviceKey(_store, ServerAddress.Default, log).LoadAsync());

        Assert.Same(failure, Assert.Single(log.Entries).Error);
    }

    [Fact]
    public async Task A_deleted_key_stops_being_used_even_when_the_store_fails()
    {
        var key = new DeviceKey(_store, ServerAddress.Default);
        await key.SaveAsync(Key);
        _store.OnDelete = new KeyStoreException("No.");

        await Assert.ThrowsAsync<KeyStoreException>(key.DeleteAsync);
        Assert.Null(key.Current);

        _store.OnDelete = null;
        await key.DeleteAsync();
        Assert.Null(_store.Saved);
    }
}
