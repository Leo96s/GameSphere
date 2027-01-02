using System.Text.Json.Serialization;

namespace GameSphere_desktop.Stores;

/// <summary>How the last reading of Steam by the site ended.</summary>
public enum SteamReading
{
    None,
    Read,
    NotLinked,
    Private,
    Unavailable,
    Offline,
}

/// <summary>Why the hours of Epic are not from the last reading.</summary>
public enum EpicFailure
{
    None,
    SessionMissing,
    SessionExpired,
    Unavailable,
    Offline,
}

/// <summary>The last total of a game that the site accepted.</summary>
/// <param name="Store"><c>epic</c>, <c>heroic</c>, <c>steam-shortcut</c> or <c>steam-official</c>.</param>
public sealed record SentHours(int GameId, string Store, int Minutes);

/// <summary>A game brought from the Epic account that this PC may not have installed.</summary>
public sealed record BroughtGame(string AppName, string Title, int GameId);

/// <summary>What was sent of the record of a game since the app opened, only as a hash.</summary>
public sealed record SentRecord(int GameId, int SteamAppId, string Hash);

/// <summary>What is kept about the hours of the stores. All of it belongs to one account of the site.</summary>
public sealed record StoreState
{
    public static StoreState None { get; } = new();

    public bool IsEpicLinked { get; init; }

    /// <summary>When the last reading started, whether it worked or not.</summary>
    public DateTimeOffset? AskedAt { get; init; }

    /// <summary>When the hours of Epic were last read and sent.</summary>
    public DateTimeOffset? EpicReadAt { get; init; }

    public EpicFailure EpicFailure { get; init; }

    public DateTimeOffset? SteamReadAt { get; init; }

    public SteamReading Steam { get; init; }

    // The generated code gives null to what a file does not have, where reflection kept the value written here.
    public IReadOnlyList<SentHours> Sent { get; init => field = value ?? []; } = [];

    public IReadOnlyList<BroughtGame> Brought { get; init => field = value ?? []; } = [];

    /// <summary>Games that the site no longer has, to which nothing is sent.</summary>
    public IReadOnlyList<int> Missing { get; init => field = value ?? []; } = [];

    // Never on disk, so that each opening sends each record once.
    [JsonIgnore]
    public IReadOnlyList<SentRecord> Records { get; init; } = [];

    // A file edited by hand can have nulls where the types say there are none.
    internal bool IsWhole() =>
        Sent is not null && Sent.All(sent => sent is { Store: not null })
        && Brought is not null && Brought.All(game => game is { AppName: not null, Title: not null })
        && Missing is not null;
}
