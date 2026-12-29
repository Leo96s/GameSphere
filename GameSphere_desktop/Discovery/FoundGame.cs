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
    Minecraft,
}

/// <summary>The part of Heroic that installed a game: Epic, GOG, Amazon or added by hand.</summary>
public enum HeroicRunner
{
    Legendary,
    Gog,
    Nile,
    Sideload,
}

/// <summary>How Heroic knows a game.</summary>
/// <param name="AppName">For the Epic ones, the number with which Epic knows the game too.</param>
public sealed record HeroicGame(HeroicRunner Runner, string AppName);

/// <summary>A game that the person added to Steam from outside it.</summary>
/// <param name="Id">The number that Steam gave to the shortcut, without sign.</param>
/// <param name="Program">The real path of its program.</param>
public sealed record SteamShortcut(uint Id, string Program)
{
    /// <summary>The same number and the same program, as two installs of Steam can both have it.</summary>
    internal bool IsSame(SteamShortcut other) => Id == other.Id && RealPath.Comparer.Equals(Program, other.Program);
}

/// <summary>A game installed in this PC. <see cref="Minutes"/> is null when the PC does not know the time played.</summary>
/// <param name="IsProgram">The path is a program that other games can share, such as flatpak, so it does not tell which game this is.</param>
public sealed record FoundGame(
    string Title, GameStore Store, string Path, int? SteamAppId, int? Minutes, bool NeedsConfirmation, bool IsProgram = false)
{
    public HeroicGame? Heroic { get; init; }

    public SteamShortcut? Shortcut { get; init; }

    /// <summary>The shortcuts that the search found to be this same game, as they were found.</summary>
    internal IReadOnlyList<FoundGame> Shortcuts { get; init; } = [];

    /// <summary>A program that was added to Steam, and not yet taken for another game.</summary>
    internal bool IsShortcut => IsProgram && Shortcut is not null;
}
