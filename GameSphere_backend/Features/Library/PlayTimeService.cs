using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;

namespace GameSphere_backend.Features.Library;

/// <summary>Records the played hours of a game, one value for each source.</summary>
public sealed class PlayTimeService(AppDbContext context, LibraryService library, TimeProvider clock)
{
    public const int MaxFileBytes = 256 * 1024;

    public async Task<ServiceResponse<LibraryEntryDto>> SetAsync(int userId, int id, int minutes, CancellationToken cancellationToken)
    {
        var entry = await library.FindOwnedAsync(userId, id, cancellationToken);
        return entry is null
            ? LibraryService.NotFound()
            : await RecordAsync(entry, PlayTimeSource.Manual, minutes, cancellationToken);
    }

    public async Task<ServiceResponse<LibraryEntryDto>> ImportAsync(int userId, int id, IFormFile file, CancellationToken cancellationToken)
    {
        var entry = await library.FindOwnedAsync(userId, id, cancellationToken);
        if (entry is null)
        {
            return LibraryService.NotFound();
        }

        if (file.Length > MaxFileBytes)
        {
            return FeatureResponse.Fail<LibraryEntryDto>("TooLarge", "hours_file_too_large");
        }

        var isJson = file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        if (!isJson && !file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "hours_file_type");
        }

        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        if (PlayTimeFileParser.Parse(content.ToArray(), isJson) is not { } rows)
        {
            return FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "hours_file_invalid");
        }

        var row = rows.FirstOrDefault(candidate => string.Equals(candidate.Title, entry.Title, StringComparison.OrdinalIgnoreCase));
        return row is null
            ? FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "hours_game_not_found")
            : await RecordAsync(entry, PlayTimeSource.File, row.Minutes, cancellationToken);
    }

    /// <summary>Entering hours is a choice of source, so that source becomes the one that counts.</summary>
    private async Task<ServiceResponse<LibraryEntryDto>> RecordAsync(
        LibraryEntry entry, PlayTimeSource source, int minutes, CancellationToken cancellationToken)
    {
        var record = entry.PlayTimes.FirstOrDefault(candidate => candidate.Source == source);
        if (record is null)
        {
            record = new PlayTimeRecord { Source = source };
            entry.PlayTimes.Add(record);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        record.Minutes = minutes;
        record.RecordedAt = now;
        entry.SelectedPlayTimeSource = source;
        entry.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        return FeatureResponse.Ok(LibraryEntryDto.From(entry));
    }
}
