using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.PlaySessions;
using GameSphere_backend.Features.StoreHours;
using GameSphere_backend.Models.BackendModels;

namespace GameSphere_backend.Features.Library;

/// <summary>
/// A game in one user's library. The details live here, and not in a shared game record,
/// because each user has their own.
/// </summary>
public sealed class LibraryEntry
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxReviewLength = 4000;
    public const int MaxReviewScore = 10;
    public const int MaxContentTypeLength = 20;

    private static readonly CardColor[] Colors = Enum.GetValues<CardColor>();

    public int Id { get; set; }

    public int UserId { get; set; }

    public User? User { get; set; }

    public required string Title { get; set; }

    public string Description { get; set; } = string.Empty;

    public List<string> Genres { get; set; } = [];

    public DateOnly? ReleaseDate { get; set; }

    public CardColor CardColor { get; set; }

    public GameStatus Status { get; set; }

    /// <summary>The source whose hours count. Sources are never added together.</summary>
    public PlayTimeSource? SelectedPlayTimeSource { get; set; }

    /// <summary>The number of the last uploaded save. Numbers are not reused after a deletion.</summary>
    public int LastSaveVersion { get; set; }

    /// <summary>The game whose achievements are used. Null until a save with progress fixes it.</summary>
    public string? GameKey { get; set; }

    /// <summary>The game chosen in the catalogue, which gives the cover. Null for a game filled in by hand.</summary>
    public int? CatalogGameId { get; set; }

    public CatalogGame? CatalogGame { get; set; }

    /// <summary>The Steam game that gives the hours. Null until one is found or chosen.</summary>
    public int? SteamAppId { get; set; }

    /// <summary>When the Steam achievements are read next. Null when there is nothing to read.</summary>
    public DateTime? SteamAchievementsDueAt { get; set; }

    /// <summary>
    /// If the game of <see cref="SteamAppId"/> is in the linked Steam account. Only the list of games read from the account
    /// says it. Null while it is not known.
    /// </summary>
    public bool? IsInSteamAccount { get; set; }

    /// <summary>The record that the game keeps on a PC already had an achievement of <see cref="SteamAppId"/>.</summary>
    public bool HasSteamRecord { get; set; }

    /// <summary>The private review. The three fields are null together.</summary>
    public int? ReviewScore { get; set; }

    public string? ReviewText { get; set; }

    public DateTime? ReviewedAt { get; set; }

    /// <summary>
    /// When each of these was last changed by hand, so that a change made offline does not replace a newer one.
    /// Null while it never was, which any change beats.
    /// </summary>
    public DateTime? StatusChangedAt { get; set; }

    public DateTime? ColorChangedAt { get; set; }

    public DateTime? ReviewChangedAt { get; set; }

    /// <summary>Typed, imported or chosen. Stores and sessions do not count.</summary>
    public DateTime? HoursChangedAt { get; set; }

    /// <summary>The image of the user in the save storage, which wins over the catalogue. Null without one.</summary>
    public Guid? CoverKey { get; set; }

    public string? CoverContentType { get; set; }

    public long? CoverSizeBytes { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<PlayTimeRecord> PlayTimes { get; set; } = [];

    private bool HasTypedTime => PlayTimes.Any(record => record.Source is PlayTimeSource.Manual or PlayTimeSource.File);

    /// <summary>A game added by an import, with the details of the catalogue when it is known there.</summary>
    public static LibraryEntry FromCatalog(int userId, string title, CatalogGameDetails? known, int? steamAppId, DateTime now) => new()
    {
        UserId = userId,
        Title = title,
        Description = known?.Description ?? string.Empty,
        Genres = known?.Genres.ToList() ?? [],
        ReleaseDate = known?.ReleaseDate,
        CardColor = Colors[(steamAppId ?? known?.Id ?? title.Length) % Colors.Length],
        CatalogGameId = known?.Id,
        SteamAppId = steamAppId,
        CreatedAt = now,
        UpdatedAt = now,
    };

    /// <summary>
    /// The hours of Steam, which the hours of the app follow when they count the same time. Without typed hours,
    /// they also follow from the first time that Steam has more.
    /// </summary>
    public void SetSteamTime(int minutes, DateTime now)
    {
        SetPlayTime(PlayTimeSource.Steam, minutes, now);
        // They only go up, and never past what a source can hold.
        var total = Math.Min(minutes, PlayTimeRecord.MaxMinutes);
        if (Find(PlayTimeSource.Pc) is { } app && app.Minutes < total && (app.FollowsSteam || !HasTypedTime))
        {
            AnchorAppTime(total, now, now).FollowsSteam = true;
        }

        if (SelectedPlayTimeSource == PlayTimeSource.Epic && Find(PlayTimeSource.Steam)!.Minutes > (Find(PlayTimeSource.Epic)?.Minutes ?? 0))
        {
            SelectedPlayTimeSource = PlayTimeSource.Steam;
        }
    }

    /// <summary>
    /// The total that a store knows. It only raises the hours, is never added to them and does not replace
    /// hours that the person typed.
    /// </summary>
    public void RaiseToStoreTime(HoursStore store, int minutes, DateTime now)
    {
        var total = Math.Min(minutes, PlayTimeRecord.MaxMinutes);
        if (total == 0)
        {
            return;
        }

        var isEpic = store == HoursStore.Epic;
        if (isEpic && (Find(PlayTimeSource.Epic)?.Minutes ?? -1) < total)
        {
            SetPlayTime(PlayTimeSource.Epic, total, now);
        }

        var isTyped = HasTypedTime;
        if (!isTyped && Find(PlayTimeSource.Pc) is { } app && app.Minutes < total)
        {
            AnchorAppTime(total, now, now);
            app.FollowsEpic |= isEpic;
        }

        if (SelectedPlayTimeSource is PlayTimeSource.Manual or PlayTimeSource.File
            || (isTyped && SelectedPlayTimeSource == PlayTimeSource.Pc)
            || (SelectedPlayTimeSource is { } selected && Find(selected)?.Minutes >= total))
        {
            return;
        }

        // With typed hours, a chosen platform only gives way to another platform.
        if (!isTyped && Find(PlayTimeSource.Pc)?.Minutes >= total)
        {
            SelectedPlayTimeSource = PlayTimeSource.Pc;
        }
        else if (isEpic)
        {
            SelectedPlayTimeSource = PlayTimeSource.Epic;
        }
        else if (!isTyped)
        {
            AnchorAppTime(total, now, now);
            SelectedPlayTimeSource = PlayTimeSource.Pc;
        }
    }

    /// <summary>Removes the hours of Epic, and from the app those that came with them.</summary>
    public void RemoveEpicTime(IReadOnlyList<PlaySession> sessions, DateTime now)
    {
        PlayTimes.RemoveAll(record => record.Source == PlayTimeSource.Epic);
        if (PlayTimes.FirstOrDefault(record => record.FollowsEpic) is { } app)
        {
            app.FollowsEpic = false;
            KeepOnlySessions(app, sessions, now);
            FollowRemainingStore(app, PlayTimeSource.Steam, app.FollowsSteam, now);
        }

        SelectLatestIfGone();
    }

    /// <summary>The hours of the app that came from a store leave with it. What the sessions saw stays.</summary>
    public void KeepOnlySessions(PlayTimeRecord app, IReadOnlyList<PlaySession> sessions, DateTime now)
    {
        if (sessions.Count == 0)
        {
            PlayTimes.Remove(app);
            return;
        }

        // It goes on following Steam, so the hours come back if Steam is linked again.
        AnchorAppTime(0, null, now);
        SetPlayTime(PlayTimeSource.Pc, AppHours.Total(0, null, sessions), now);
    }

    /// <summary>
    /// After a store left, the hours of the app count again with those of the other one, and follow it from then on.
    /// With typed hours, only if they already followed it.
    /// </summary>
    public void FollowRemainingStore(PlayTimeRecord app, PlayTimeSource store, bool followed, DateTime now)
    {
        if (!PlayTimes.Contains(app) || Find(store) is not { } record || (!followed && HasTypedTime))
        {
            return;
        }

        app.FollowsSteam |= store == PlayTimeSource.Steam;
        app.FollowsEpic |= store == PlayTimeSource.Epic;
        if (app.Minutes < record.Minutes)
        {
            AnchorAppTime(record.Minutes, now, now);
        }
    }

    /// <summary>After a source was removed, another one counts.</summary>
    public void SelectLatestIfGone()
    {
        if (PlayTimes.All(record => record.Source != SelectedPlayTimeSource))
        {
            SelectedPlayTimeSource = PlayTimes.MaxBy(record => record.RecordedAt)?.Source;
        }
    }

    /// <summary>Sets the number that the hours of the app go on from. It is true at <paramref name="anchorAt"/>.</summary>
    public PlayTimeRecord AnchorAppTime(int minutes, DateTime? anchorAt, DateTime now)
    {
        var app = SetPlayTime(PlayTimeSource.Pc, minutes, now);
        app.AnchorMinutes = minutes;
        app.AnchorAt = anchorAt;
        return app;
    }

    /// <summary>Hours that the person typed or chose are the new start of the app, if it has hours, and end its link to the stores.</summary>
    public void FollowTypedTime(int minutes, DateTime now)
    {
        if (PlayTimes.Any(record => record.Source == PlayTimeSource.Pc))
        {
            var app = AnchorAppTime(minutes, now, now);
            app.FollowsSteam = false;
            app.FollowsEpic = false;
        }
    }

    /// <summary>Replaces the hours of one source. Needs <see cref="PlayTimes"/> loaded.</summary>
    public PlayTimeRecord SetPlayTime(PlayTimeSource source, int minutes, DateTime now)
    {
        var record = Find(source);
        if (record is null)
        {
            record = new PlayTimeRecord { Source = source };
            PlayTimes.Add(record);
        }

        record.Minutes = minutes;
        record.RecordedAt = now;
        return record;
    }

    private PlayTimeRecord? Find(PlayTimeSource source) => PlayTimes.FirstOrDefault(record => record.Source == source);
}
