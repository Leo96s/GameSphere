using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace GameSphere_desktop.Discovery;

/// <summary>A game a store wrote in the Windows registry. Some stores do not write the title.</summary>
public sealed record RegisteredGame(string? Title, string Path);

public interface IStoreRegistry
{
    IReadOnlyList<RegisteredGame> Games(GameStore store);
}

public static class StoreRegistry
{
    /// <summary>The real registry on Windows, and an empty one anywhere else.</summary>
    public static IStoreRegistry ForThisPc(IErrorLog log)
        => OperatingSystem.IsWindows() ? new WindowsStoreRegistry(log) : new EmptyStoreRegistry();
}

internal sealed class EmptyStoreRegistry : IStoreRegistry
{
    public IReadOnlyList<RegisteredGame> Games(GameStore store) => [];
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsStoreRegistry(IErrorLog log) : IStoreRegistry
{
    public IReadOnlyList<RegisteredGame> Games(GameStore store) => store switch
    {
        GameStore.Gog => Read(@"GOG.com\Games", (_, game) =>
            string.IsNullOrEmpty(game.GetValue("dependsOn") as string) ? Entry(game.GetValue("gameName"), game.GetValue("path")) : null),
        GameStore.Ubisoft => Read(@"Ubisoft\Launcher\Installs", (_, game) => Entry(null, game.GetValue("InstallDir"))),
        GameStore.Rockstar => Read("Rockstar Games", (name, game) => Entry(name, game.GetValue("InstallFolder"))),
        _ => [],
    };

    private static RegisteredGame? Entry(object? title, object? path)
        => path is string text ? new RegisteredGame(title as string, text) : null;

    private List<RegisteredGame> Read(string key, Func<string, RegistryKey, RegisteredGame?> read)
    {
        var games = new List<RegisteredGame>();
        try
        {
            // These stores are 32-bit programs, so this is where Windows keeps their keys.
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var store = machine.OpenSubKey(@"SOFTWARE\" + key);
            foreach (var name in store?.GetSubKeyNames() ?? [])
            {
                using var game = store!.OpenSubKey(name);
                if (game is not null && read(name, game) is { } entry)
                {
                    games.Add(entry);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            log.Write("Discovery registry", error);
        }

        return games;
    }
}
