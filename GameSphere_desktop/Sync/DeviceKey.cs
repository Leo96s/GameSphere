using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

/// <summary>The key of this PC, kept together with the only address it can be sent to.</summary>
public sealed partial class DeviceKey(IKeyStore store, ServerAddress address)
{
    private volatile string? _current;

    /// <summary>The key in use, or null when the PC is not linked. Only has a value after it is loaded or saved.</summary>
    public string? Current => _current;

    /// <summary>Reads the key. One that belongs to another address is not used.</summary>
    public async Task<string?> LoadAsync()
    {
        var parts = (await store.ReadAsync())?.Split('\n');
        _current = parts is [var owner, var key] && owner == address.ToString() && IsValid(key) ? key : null;
        return _current;
    }

    public async Task SaveAsync(string key)
    {
        await store.SaveAsync($"{address}\n{key}");
        _current = key;
    }

    /// <summary>Stops using the key at once, even if the store then fails to delete it.</summary>
    public async Task DeleteAsync()
    {
        _current = null;
        await store.DeleteAsync();
    }

    /// <summary>Only what can go in a header.</summary>
    internal static bool IsValid([NotNullWhen(true)] string? key) => key is not null && Shape().IsMatch(key);

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,200}\z")]
    private static partial Regex Shape();
}
