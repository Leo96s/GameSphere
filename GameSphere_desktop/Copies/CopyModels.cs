using System.Security.Cryptography;
using System.Text;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Copies;

public enum CopyKind
{
    World,
    Save,
}

/// <summary>Why a copy that is wanted was not made yet.</summary>
public enum CopyWait
{
    /// <summary>Its turn did not come, or its game is open.</summary>
    Waiting,
    /// <summary>The game was opened in the middle.</summary>
    Cancelled,
    Failed,
    /// <summary>No space in the disk, or within the limit without deleting an only copy.</summary>
    NoSpace,
    /// <summary>The folder of the copies is not there.</summary>
    FolderMissing,
}

/// <summary>What is copied: a world of Minecraft, or the save of a game that is too big for the site.</summary>
/// <param name="Subject">What tells the copies of one thing from those of another.</param>
/// <param name="Game">The <see cref="Sync.LocalGame.Id"/>.</param>
/// <param name="From">Where it comes from, such as the launcher and instance of a world, or the folder and name of a save.</param>
/// <param name="Source">The folder of the world, or the save file.</param>
public sealed record CopyRequest(string Subject, CopyKind Kind, Guid Game, string Name, string? From, string Source)
{
    /// <summary>The <see cref="Subject"/> of a world has its seed, so another world in the same folder can be told.</summary>
    public bool HasSeed { get; init; }

    /// <summary>Each file has its own copies, so those of one save never take the place of another's.</summary>
    public static CopyRequest OfSave(Guid game, string title, string file) => new(
        SaveSubject(game, file), CopyKind.Save, game, title,
        $"{Path.GetFileName(Path.GetDirectoryName(file))}/{Path.GetFileName(file)}", file);

    public static string SaveSubject(Guid game, string file)
    {
        var path = RealPath.Of(file);
        if (OperatingSystem.IsWindows())
        {
            path = path.ToUpperInvariant();
        }

        return $"save:{game:N}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..32]}";
    }
}

/// <summary>A copy that was made and verified.</summary>
/// <param name="Bytes">The size of the zip.</param>
public sealed record CopyEntry(
    Guid Id, string Subject, CopyKind Kind, Guid Game, string Name, string? From, string Folder, string FileName, long Bytes,
    DateTimeOffset TakenAt)
{
    internal string FilePath => Path.Combine(Folder, FileName);
}

public sealed record WaitingCopy(CopyRequest Request, CopyWait Reason);

/// <param name="IsMissing">The file is not where it was.</param>
public sealed record CopyRow(CopyEntry Copy, bool IsMissing);

/// <summary>Everything about one world or save: its copies, the newest first, and what still waits.</summary>
/// <param name="Percent">Of the copy being made now.</param>
public sealed record CopySubject(
    string Subject, CopyKind Kind, Guid Game, string Name, string? From, IReadOnlyList<CopyRow> Copies, CopyWait? Waiting,
    int? Percent);

/// <summary>The copy being made.</summary>
public sealed record CopyProgress(string Subject, Guid Game, int Percent);

public enum CopyFolderAnswer
{
    Kept,
    /// <summary>Inside a world, a game folder or the temporary folder.</summary>
    Refused,
    Missing,
}

public enum CopySaveAnswer
{
    Saved,
    /// <summary>Inside a world or a game folder, or over another copy.</summary>
    Refused,
    /// <summary>The copy is no longer where it was.</summary>
    Missing,
    NoSpace,
    Failed,
}
