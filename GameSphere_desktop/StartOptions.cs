using System.Security.Cryptography;
using System.Text;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop;

/// <summary>
/// How the app was started. <c>--data &lt;folder&gt;</c> uses another folder, with its own window, key and state, to try
/// the app without touching the real one. <c>--background</c> opens it in the tray.
/// </summary>
internal sealed class StartOptions
{
    private readonly string? _folder;

    private StartOptions(string? folder, bool isBackground)
    {
        _folder = folder is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        IsBackground = isBackground;
    }

    public bool HasOwnFolder => _folder is not null;

    /// <summary>Opened with the system: into the tray, without showing the window.</summary>
    public bool IsBackground { get; }

    /// <summary>What opens the app again with the same folder.</summary>
    public IReadOnlyList<string> RestartArguments => _folder is null ? [] : ["--data", _folder];

    /// <summary>To show when it cannot be opened.</summary>
    public string FolderPath => _folder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "GameSphere");

    /// <summary>What tells one instance from another. Has nothing that can be read from it.</summary>
    public string InstanceName => "GameSphere-" + Hash(OperatingSystem.IsWindows() ? FolderPath.ToUpperInvariant() : FolderPath);

    public static StartOptions Read(string[] arguments)
    {
        var data = Array.IndexOf(arguments, "--data");
        return new StartOptions(
            data >= 0 && data + 1 < arguments.Length ? arguments[data + 1] : null, arguments.Contains("--background"));
    }

    public DataFolder OpenFolder() => _folder is null ? DataFolder.Default : new DataFolder(_folder);

    /// <summary>The keyring is one for the whole system, so another folder needs another name there.</summary>
    public IKeyStore KeysOfFolder(DataFolder folder, IErrorLog log) => OperatingSystem.IsWindows()
        ? KeyStores.Create(folder, log)
        : new FallbackKeyStore(new SecretServiceKeyStore("gamesphere-desktop-" + Hash(folder.Path)), new FileKeyStore(folder), log);

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
