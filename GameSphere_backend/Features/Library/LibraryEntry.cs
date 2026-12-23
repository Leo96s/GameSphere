using GameSphere_backend.Features.Catalog;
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

    /// <summary>The private review. The three fields are null together.</summary>
    public int? ReviewScore { get; set; }

    public string? ReviewText { get; set; }

    public DateTime? ReviewedAt { get; set; }

    /// <summary>The image of the user in the save storage, which wins over the catalogue. Null without one.</summary>
    public Guid? CoverKey { get; set; }

    public string? CoverContentType { get; set; }

    public long? CoverSizeBytes { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<PlayTimeRecord> PlayTimes { get; set; } = [];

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

    /// <summary>The hours of Steam, which the hours of the app follow when they count the same time.</summary>
    public void SetSteamTime(int minutes, DateTime now)
    {
        SetPlayTime(PlayTimeSource.Steam, minutes, now);
        // They only go up, and never past what a source can hold.
        var total = Math.Min(minutes, PlayTimeRecord.MaxMinutes);
        if (PlayTimes.FirstOrDefault(record => record.Source == PlayTimeSource.Pc) is { FollowsSteam: true } app && app.Minutes < total)
        {
            AnchorAppTime(total, now, now);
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

    /// <summary>Hours that the person typed or chose are the new start of the app, if it has hours, and end its link to Steam.</summary>
    public void FollowTypedTime(int minutes, DateTime now)
    {
        if (PlayTimes.Any(record => record.Source == PlayTimeSource.Pc))
        {
            AnchorAppTime(minutes, now, now).FollowsSteam = false;
        }
    }

    /// <summary>Replaces the hours of one source. Needs <see cref="PlayTimes"/> loaded.</summary>
    public PlayTimeRecord SetPlayTime(PlayTimeSource source, int minutes, DateTime now)
    {
        var record = PlayTimes.FirstOrDefault(candidate => candidate.Source == source);
        if (record is null)
        {
            record = new PlayTimeRecord { Source = source };
            PlayTimes.Add(record);
        }

        record.Minutes = minutes;
        record.RecordedAt = now;
        return record;
    }
}
