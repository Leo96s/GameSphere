namespace GameSphere_backend.Features.Library;

public sealed record PlayTimeSourceDto(PlayTimeSource Source, int Minutes, DateTime RecordedAt);

public sealed record PlayTimeDto(int? Minutes, PlayTimeSource? SelectedSource, IReadOnlyList<PlayTimeSourceDto> Sources);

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
    PlayTimeDto PlayTime)
{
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
                .ToList()));
}
