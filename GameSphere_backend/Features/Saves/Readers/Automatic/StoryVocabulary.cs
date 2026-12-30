using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// The things that a save marks one by one as found or done, and the field of the furthest chapter. The names of the
/// things and the texts of the chapters never leave the reader.
/// </summary>
internal static partial class StoryVocabulary
{
    public const int MaxThings = 500;
    public const int MinThings = 2;
    public const string FoundPrefix = "auto:found:";
    public const string DonePrefix = "auto:done:";
    private const int MaxNameLength = 128;
    private const int MaxChapterLength = 300;

    /// <summary>
    /// With <c>Collected</c>, a true value without an action says that the thing was found. With <c>ThingFirst</c>, the
    /// group only counts what was done and only as in "CloudAreaCompleted". A <c>Counter</c> of the save says more.
    /// </summary>
    private static readonly (string Id, string Words, bool Collected, bool ThingFirst, string? Counter)[] Groups =
    [
        ("minigames", "minigame minigames", true, false, null), ("benches", "bench benches", true, false, null),
        ("potions", "potion potions", true, false, null), ("shrines", "shrine shrines", true, false, null),
        ("statues", "statue statues", true, false, null), ("murals", "mural murals", true, false, null),
        ("puzzles", "puzzle puzzles", false, false, "auto:puzzles"), ("stations", "station stations", false, false, null),
        ("areas", "area areas zone zones", false, true, "auto:areas"),
    ];

    private static readonly Dictionary<string, (string Id, bool Collected, bool ThingFirst)> GroupWords = Groups
        .SelectMany(group => group.Words.Split(' ').Select(word => (word, group)))
        .ToDictionary(item => item.word, item => (item.group.Id, item.group.Collected, item.group.ThingFirst));

    private static readonly HashSet<string> FoundActions = [.. "found discovered unlocked collected visited".Split(' ')];

    private static readonly HashSet<string> DoneActions = [.. "played completed complete solved finished cleared beaten".Split(' ')];

    /// <summary>The words of a level that only holds marks.</summary>
    private static readonly HashSet<string> Holders = [.. "flag flags profile save data player progress".Split(' ')];

    /// <summary>A level with one of these says nothing about what the person did.</summary>
    private static readonly HashSet<string> RefusedLevels =
        [.. "tutorial tutorials seen shown notice notices popup popups hint hints shop store".Split(' ')];

    /// <summary>
    /// States, negations and amounts: with one of these anywhere in the name of a thing, it is not one thing that was
    /// found or done. When in doubt it does not count.
    /// </summary>
    private static readonly HashSet<string> States =
    [
        .. ("not no never un locked unlockable visible hidden active inactive enabled disabled available unavailable "
            + "all any every first next new skip skipped auto music sound volume intro ui menu seen shown").Split(' '),
    ];

    public static readonly IReadOnlyList<string> Keys =
    [
        .. Groups.Where(group => !group.ThingFirst).Select(group => FoundPrefix + group.Id),
        .. Groups.Select(group => DonePrefix + group.Id),
    ];

    public static bool IsMark(string key) =>
        key.StartsWith(FoundPrefix, StringComparison.Ordinal) || key.StartsWith(DonePrefix, StringComparison.Ordinal);

    /// <returns>The counter that stands for the same as this mark, or null.</returns>
    public static string? CounterOf(string key) =>
        IsMark(key) ? Groups.FirstOrDefault(group => key.EndsWith(':' + group.Id, StringComparison.Ordinal)).Counter : null;

    /// <summary>Whether a level with this name, above the marks, refuses them.</summary>
    public static bool RefusesLevel(string name) =>
        name.Length <= MaxNameLength && (CounterVocabulary.Refuses(name) || Split(name).Any(RefusedLevels.Contains));

    /// <returns>The key of the measure of a group with this action, or null.</returns>
    public static string? KeyOf(string group, string action) =>
        !GroupWords.TryGetValue(group, out var found) ? null
        : FoundActions.Contains(action) && !found.ThingFirst ? FoundPrefix + found.Id
        : DoneActions.Contains(action) ? DonePrefix + found.Id
        : null;

    /// <summary>
    /// The one rule for the name of a mark: "Group.Thing", "Group.Thing_Action" or "ThingGroupAction". Group and action
    /// are of the dictionary; the thing is any text, of any alphabet, and may have spaces and hyphens. A space never
    /// separates the group from the thing.
    /// </summary>
    /// <returns>The measure and the thing that a true value with this name marks, or null when the name is not clear.</returns>
    public static (string Key, string Thing)? Mark(string name)
    {
        if (name.Length > MaxNameLength)
        {
            return null;
        }

        var separator = name.AsSpan().IndexOfAny("._:/-");
        var head = separator < 0 ? [] : Split(name[..separator]);
        var group = head.Where(word => !Holders.Contains(word)).ToList();
        if (group is [var named] && GroupWords.TryGetValue(named, out var found))
        {
            return found.ThingFirst ? null : AfterGroup(name[(separator + 1)..], named, found, head.Count == 1);
        }

        // <Thing><Group><action>, under no other level than one that only holds marks.
        if (group.Count > 0 || RefusesLevel(name))
        {
            return null;
        }

        var words = Split(separator < 0 ? name : name[(separator + 1)..]).Where(word => word is not ("have" or "has")).ToList();
        if (words is ["b", ..])
        {
            words.RemoveAt(0);
        }

        return words.Count > 2 && !words.Take(words.Count - 2).Any(States.Contains) && KeyOf(words[^2], words[^1]) is { } measure
            ? (measure, string.Join(' ', words[..^2]))
            : null;
    }

    /// <summary>The words that refuse a counter refuse a thing only when they are all of its name: "Minigame.Bomb Run" is one.</summary>
    private static (string Key, string Thing)? AfterGroup(
        string rest, string group, (string Id, bool Collected, bool ThingFirst) found, bool isBare)
    {
        var parts = rest.Split(['_', '.', ':', '/']);
        if (parts.Length > 2)
        {
            return null;
        }

        var thing = Split(parts[0]);
        string? key = null;
        if (parts.Length == 2)
        {
            // Only an action can follow the thing.
            if (Split(parts[1]).Where(word => word is not ("have" or "has")).ToList() is not [var action]
                || (key = KeyOf(group, action)) is null)
            {
                return null;
            }
        }
        else if (thing.Count > 1 && KeyOf(group, thing[^1]) is { } last)
        {
            key = last;
            thing.RemoveAt(thing.Count - 1);
        }
        else if (isBare && found.Collected)
        {
            key = FoundPrefix + found.Id;
        }

        return key is null || thing.Count == 0 || thing.Any(States.Contains)
            || (thing is [var only] && (CounterVocabulary.Refuses(only) || RefusedLevels.Contains(only) || KeyOf(group, only) is not null))
                ? null
                : (key, string.Join(' ', thing));
    }

    /// <summary>"furthest", "highest" or "latest" chapter, unlocked or reached. A current or last saved one goes back.</summary>
    public static bool IsFurthestChapter(string name)
    {
        if (name.Length > MaxNameLength)
        {
            return false;
        }

        var words = Split(name);
        return words.Count(word => word is "furthest" or "highest" or "latest") == 1
            && words.Count(word => word == "chapter") == 1
            && words.Count(word => word is "unlocked" or "reached") <= 1
            && words.All(word => word is "furthest" or "highest" or "latest" or "chapter" or "unlocked" or "reached");
    }

    /// <returns>What stands for the chapter, never its text, or null when the value does not name one.</returns>
    public static string? Impression(string value)
    {
        var text = value.Trim();
        return text.Length is 0 or > MaxChapterLength || text.Equals("None", StringComparison.OrdinalIgnoreCase)
            || SaveText.TryNumber(text, out _)
                ? null
                : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static List<string> Split(string name) => WordParts().Matches(name.Normalize()).Select(match => match.Value.ToLowerInvariant()).ToList();

    // Letters of any alphabet; the marks that stay apart from their letter go with it.
    [GeneratedRegex(@"\p{Lu}+(?![\p{Ll}\p{M}])|\p{Lu}?[\p{Ll}\p{M}]+|[\p{Lo}\p{Lt}\p{Lm}\p{M}]+|\p{Nd}+")]
    private static partial Regex WordParts();
}
