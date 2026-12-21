using GameSphere_backend.Features.Catalog;

namespace GameSphere_backend.Features.Library;

public sealed record PlayTimeSourceDto(PlayTimeSource Source, int Minutes, DateTime RecordedAt);

public sealed record PlayTimeDto(int? Minutes, PlayTimeSource? SelectedSource, IReadOnlyList<PlayTimeSourceDto> Sources);

/// <summary>What a card of the library shows about the saves and achievements of its game.</summary>
public sealed record GameProgressDto(int Completed, int Total, DateTime? LastSaveAt);

public sealed record LibraryEntryDto(
    int Id,
    string Title,
    string Description,
    IReadOnlyList<string> Genres,
    DateOnly? ReleaseDate,
    CardColor CardColor,
    GameStatus Status,
    int? CatalogId,
    string? CoverUrl,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    PlayTimeDto PlayTime,
    GameLengthDto? Length)
{
    /// <summary>Only filled when the library is read. Null in the answers to changes.</summary>
    public GameProgressDto? Progress { get; init; }

    public static LibraryEntryDto From(LibraryEntry entry) => new(
        entry.Id,
        entry.Title,
        entry.Description,
        entry.Genres,
        entry.ReleaseDate,
        entry.CardColor,
        entry.Status,
        entry.CatalogGameId,
        entry.CatalogGame?.CoverUrl,
        entry.CreatedAt,
        entry.UpdatedAt,
        new PlayTimeDto(
            entry.PlayTimes.FirstOrDefault(record => record.Source == entry.SelectedPlayTimeSource)?.Minutes,
            entry.SelectedPlayTimeSource,
            entry.PlayTimes
                .OrderBy(record => record.Source)
                .Select(record => new PlayTimeSourceDto(record.Source, record.Minutes, record.RecordedAt))
                .ToList()),
        GameLengthDto.From(entry.CatalogGame));
}
