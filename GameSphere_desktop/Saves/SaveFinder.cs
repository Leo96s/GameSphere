using System.Text.RegularExpressions;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Saves;

/// <summary>The files of a game at one moment: path, size and date. Nothing is read from them.</summary>
public sealed class FolderSnapshot
{
    internal Dictionary<string, Entry> Files { get; } = new(RealPath.Comparer);

    /// <summary>Too many files to tell which changed.</summary>
    internal bool IsTooBig { get; set; }

    internal bool IsChanged(string path, FolderSnapshot before)
        => !before.Files.TryGetValue(path, out var old) || (old.Bytes, old.ChangedAt) != (Files[path].Bytes, Files[path].ChangedAt);

    internal bool IsSameAs(FolderSnapshot other)
        => IsTooBig == other.IsTooBig && Files.Count == other.Files.Count && Files.Keys.All(path => other.Files.ContainsKey(path) && !IsChanged(path, other));

    /// <param name="InFolders">In the folders of the game, and not only next to the chosen file.</param>
    internal readonly record struct Entry(long Bytes, DateTime ChangedAt, bool IsExclusive, bool InFolders);
}

/// <summary>Compares the folders of a game before and after it was open.</summary>
public sealed class SaveFinder(ISaveFolders folders, IErrorLog log)
{
    private const int MaxLevels = 12;
    private const int MaxFiles = 20_000;
    private const int MinSlotStart = 3;
    private const int MaxSlots = 200;

    public FolderSnapshot Snapshot(LocalGame game, CancellationToken cancellationToken = default)
    {
        var snapshot = new FolderSnapshot();
        var read = 0;
        foreach (var folder in folders.Of(game))
        {
            Walk(snapshot, folder.Path, folder, 1, ref read, cancellationToken);
        }

        // The chosen file can be anywhere.
        if (game.SaveChoice is { Kind: SaveChoiceKind.File, Path: { } chosen })
        {
            AddNextTo(snapshot, chosen);
        }

        return snapshot;
    }

    /// <summary>The new and changed files that can be saves, the signed ones first and then the newest.</summary>
    public IReadOnlyList<SaveCandidate> Candidates(FolderSnapshot before, FolderSnapshot after) =>
    [
        .. Changed(before, after)
            .Select(file => (file.Key, file.Value, Flaw: SaveRules.Check(file.Key)))
            // What cannot be read may be the save.
            .Where(file => file.Flaw is SaveFlaw.None or SaveFlaw.Unreadable)
            .Select(file => Candidate(file.Key, file.Value) with { IsUnreadable = file.Flaw == SaveFlaw.Unreadable })
            .OrderByDescending(candidate => candidate.HasSign)
            .ThenByDescending(candidate => candidate.ChangedAt),
    ];

    /// <summary>
    /// The new and changed files that look like saves and are too big for the site: only the person can choose one, and
    /// then it is kept in this PC.
    /// </summary>
    public IReadOnlyList<SaveCandidate> BigCandidates(FolderSnapshot before, FolderSnapshot after) =>
    [
        .. Changed(before, after)
            .Where(file => SaveRules.HasSign(file.Key) && SaveRules.Check(file.Key) == SaveFlaw.TooLarge && !IsRefused(file.Key))
            .Select(file => Candidate(file.Key, file.Value))
            .OrderByDescending(candidate => candidate.ChangedAt),
    ];

    private static IEnumerable<KeyValuePair<string, FolderSnapshot.Entry>> Changed(FolderSnapshot before, FolderSnapshot after) =>
        before.IsTooBig || after.IsTooBig
            ? []
            : after.Files.Where(file => file.Value.InFolders && after.IsChanged(file.Key, before));

    // One that cannot be read may be the save.
    private static bool IsRefused(string path)
    {
        try
        {
            return SaveRules.StartsRefused(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The newest of the changed files with the name of the chosen one, with any other numbers, in its folder or in the one
    /// of another slot. When that one is too large or unreadable, no other takes its place; the path of a too large one is
    /// still given, to be copied.
    /// </summary>
    internal (string? Path, SaveFlaw Flaw) Successor(FolderSnapshot before, FolderSnapshot after, string chosen)
    {
        var (folder, name) = (Path.GetDirectoryName(chosen)!, Pattern(chosen));
        foreach (var file in after.Files
            .Where(file => IsSameOrOtherSlot(Path.GetDirectoryName(file.Key)!, folder) && name.IsMatch(Path.GetFileName(file.Key))
                && after.IsChanged(file.Key, before))
            .OrderByDescending(file => file.Value.ChangedAt))
        {
            switch (SaveRules.Check(file.Key))
            {
                case SaveFlaw.None:
                    return (file.Key, SaveFlaw.None);
                case SaveFlaw.TooLarge:
                    return (file.Key, SaveFlaw.TooLarge);
                case SaveFlaw.Unreadable:
                    return (null, SaveFlaw.Unreadable);
            }
        }

        return (null, SaveFlaw.None);
    }

    /// <summary>Some games keep each slot in a folder, such as SAVEFILE01 and SAVEFILE0A: the same start before a number.</summary>
    private static bool IsSameOrOtherSlot(string folder, string chosen)
    {
        if (RealPath.Comparer.Equals(folder, chosen))
        {
            return true;
        }

        var (start, chosenStart) = (SlotStart(folder), SlotStart(chosen));
        return start is not null && chosenStart is not null && RealPath.Comparer.Equals(start, chosenStart)
            && RealPath.Comparer.Equals(Path.GetDirectoryName(folder), Path.GetDirectoryName(chosen));
    }

    /// <summary>What comes before the first number. Null when it is too short to tell that two folders go together.</summary>
    private static string? SlotStart(string folder)
    {
        var name = Path.GetFileName(folder);
        var number = name.AsSpan().IndexOfAnyInRange('0', '9');
        return number >= MinSlotStart ? name[..number] : null;
    }

    private static Regex Pattern(string chosen)
    {
        var name = Regex.Replace(Regex.Escape(Path.GetFileName(chosen)), "[0-9]+", "[0-9]+");
        return new Regex($@"\A{name}\z", OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);
    }

    private static SaveCandidate Candidate(string path, FolderSnapshot.Entry file)
        => new(path, file.Bytes, new DateTimeOffset(file.ChangedAt, TimeSpan.Zero), SaveRules.HasSign(path));

    /// <summary>Notes the files with the name of the chosen one, with any other numbers, in its folder and in the other slots.</summary>
    internal void AddNextTo(FolderSnapshot snapshot, string chosen)
    {
        var own = Path.GetDirectoryName(chosen)!;
        AddIn(snapshot, own, chosen);
        if (SlotStart(own) is null || Path.GetDirectoryName(own) is not { } parent)
        {
            return;
        }

        try
        {
            foreach (var slot in new DirectoryInfo(parent).EnumerateDirectories("*", Everything())
                .Where(slot => slot.FullName != own && IsSameOrOtherSlot(slot.FullName, own)).Take(MaxSlots))
            {
                AddIn(snapshot, slot.FullName, chosen);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Saves.Snapshot", exception);
        }
    }

    private void AddIn(FolderSnapshot snapshot, string path, string chosen)
    {
        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists || !SaveRules.IsWithoutLinks(folder.FullName))
            {
                return;
            }

            var name = Pattern(chosen);
            foreach (var file in folder.EnumerateFiles("*", Everything()).Where(file => name.IsMatch(file.Name) && file.LinkTarget is null))
            {
                snapshot.Files.TryAdd(file.FullName, Read(file, isExclusive: false, inFolders: false));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Saves.Snapshot", exception);
        }
    }

    private void Walk(
        FolderSnapshot snapshot, string path, SaveFolder folder, int level, ref int read, CancellationToken cancellationToken)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            var parent = Path.GetFileName(path);
            foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*", Everything()))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (snapshot.IsTooBig)
                {
                    return;
                }

                // Links are never followed.
                if (entry.LinkTarget is not null)
                {
                    continue;
                }

                if (entry is DirectoryInfo)
                {
                    if (level < MaxLevels && !SaveRules.IsIgnoredFolder(entry.Name, parent))
                    {
                        Walk(snapshot, entry.FullName, folder, level + 1, ref read, cancellationToken);
                    }
                }
                else if (++read > MaxFiles)
                {
                    snapshot.IsTooBig = true;
                }
                else if (!SaveRules.IsIgnoredFile(entry.Name) && !snapshot.Files.ContainsKey(entry.FullName))
                {
                    snapshot.Files.Add(entry.FullName, Read((FileInfo)entry, folder.IsExclusive, inFolders: true));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Saves.Snapshot", exception);
        }
    }

    // On Windows the date given by the listing of a folder can be late, so each file is asked again.
    private static FolderSnapshot.Entry Read(FileInfo file, bool isExclusive, bool inFolders)
    {
        file.Refresh();
        return file.Exists ? new(file.Length, file.LastWriteTimeUtc, isExclusive, inFolders) : new(0, default, isExclusive, inFolders);
    }

    private static EnumerationOptions Everything() => new() { AttributesToSkip = 0, IgnoreInaccessible = true };
}
