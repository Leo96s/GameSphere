namespace GameSphere_desktop.Discovery;

public enum GameStore
{
    Steam,
    Epic,
    Gog,
    Ea,
    Ubisoft,
    Riot,
    Rockstar,
    Xbox,
    Heroic,
    Folder,
}

/// <summary>A game installed in this PC. <see cref="Minutes"/> is null when the PC does not know the time played.</summary>
/// <param name="IsProgram">The path is a program that other games can share, such as flatpak, so it does not tell which game this is.</param>
public sealed record FoundGame(
    string Title, GameStore Store, string Path, int? SteamAppId, int? Minutes, bool NeedsConfirmation, bool IsProgram = false);
