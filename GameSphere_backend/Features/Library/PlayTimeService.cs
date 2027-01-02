using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.PlaySessions;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Library;

/// <summary>Records the played hours of a game, one value for each source.</summary>
public sealed class PlayTimeService(AppDbContext context, LibraryService library, HourAchievements hourAchievements, TimeProvider clock)
{
    public const int MaxFileBytes = 256 * 1024;

    public async Task<ServiceResponse<LibraryEntryDto>> SetAsync(int userId, int id, int minutes, DateTime? changedAt, CancellationToken cancellationToken)
    {
        // Locked before the game is read, so that what a session or Steam wrote meanwhile is not lost.
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, id, cancellationToken) is not { } entry)
        {
            return LibraryService.NotFound();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var at = LibraryService.MadeAt(changedAt, now);
        if (changedAt is not null && entry.HoursChangedAt > at)
        {
            // Also when the game was played since, and the hours of the app count from those on.
            var isAlreadyThere = entry.PlayTimes.Any(record => record.Source == PlayTimeSource.Manual
                && record.Minutes == minutes && record.RecordedAt == entry.HoursChangedAt);
            return isAlreadyThere ? FeatureResponse.Ok(LibraryEntryDto.From(entry)) : LibraryService.Outdated();
        }

        var response = await RecordAsync(entry, PlayTimeSource.Manual, minutes, at, now, changedAt is not null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return response;
    }

    public async Task<ServiceResponse<LibraryEntryDto>> ImportAsync(int userId, int id, IFormFile file, CancellationToken cancellationToken)
    {
        if (!await context.LibraryEntries.AnyAsync(entry => entry.Id == id && entry.UserId == userId, cancellationToken))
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

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, id, cancellationToken) is not { } entry)
        {
            return LibraryService.NotFound();
        }

        var row = rows.FirstOrDefault(candidate => string.Equals(candidate.Title, entry.Title, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            return FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "hours_game_not_found");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var response = await RecordAsync(entry, PlayTimeSource.File, row.Minutes, now, now, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return response;
    }

    /// <summary>Chooses which of the known hours count. The others stay, and are never added.</summary>
    public async Task<ServiceResponse<LibraryEntryDto>> SelectAsync(int userId, int id, PlayTimeSource source, DateTime? changedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, id, cancellationToken) is not { } entry)
        {
            return LibraryService.NotFound();
        }

        if (entry.PlayTimes.FirstOrDefault(record => record.Source == source) is not { } chosen)
        {
            return FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "hours_source_missing");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var at = LibraryService.MadeAt(changedAt, now);
        if (changedAt is not null && entry.HoursChangedAt >= at && entry.SelectedPlayTimeSource == source)
        {
            return FeatureResponse.Ok(LibraryEntryDto.From(entry));
        }

        if (changedAt is not null && entry.HoursChangedAt > at)
        {
            return LibraryService.Outdated();
        }

        entry.SelectedPlayTimeSource = source;
        entry.HoursChangedAt = at;
        entry.UpdatedAt = now;
        if (source is PlayTimeSource.Manual or PlayTimeSource.File)
        {
            entry.FollowTypedTime(chosen.Minutes, at);
        }

        if (changedAt is not null)
        {
            await CountLaterSessionsAsync(entry, at, now, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncAsync(entry.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(LibraryEntryDto.From(entry));
    }

    /// <summary>
    /// Entering hours is a choice of source, so that source becomes the one that counts.
    /// The caller holds the lock of the user and owns the transaction.
    /// </summary>
    private async Task<ServiceResponse<LibraryEntryDto>> RecordAsync(
        LibraryEntry entry, PlayTimeSource source, int minutes, DateTime at, DateTime now, bool mayBeLate,
        CancellationToken cancellationToken)
    {
        entry.SetPlayTime(source, minutes, at);
        entry.FollowTypedTime(minutes, at);
        entry.SelectedPlayTimeSource = source;
        entry.HoursChangedAt = at;
        entry.UpdatedAt = now;
        if (mayBeLate)
        {
            await CountLaterSessionsAsync(entry, at, now, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncAsync(entry.Id, cancellationToken);
        return FeatureResponse.Ok(LibraryEntryDto.From(entry));
    }

    /// <summary>
    /// A change can arrive after the sessions played since it was made. The result is then the same as if it
    /// had arrived first.
    /// </summary>
    private async Task CountLaterSessionsAsync(LibraryEntry entry, DateTime at, DateTime now, CancellationToken cancellationToken)
    {
        if (entry.PlayTimes.FirstOrDefault(record => record.Source == PlayTimeSource.Pc) is not { } app)
        {
            return;
        }

        var sessions = await context.PlaySessions.Where(session => session.LibraryEntryId == entry.Id).ToListAsync(cancellationToken);
        if (AppHours.Total(0, at, sessions) == 0)
        {
            return;
        }

        if (entry.SelectedPlayTimeSource is PlayTimeSource.Manual or PlayTimeSource.File)
        {
            entry.SetPlayTime(PlayTimeSource.Pc, AppHours.Total(app.AnchorMinutes, app.AnchorAt, sessions), now);
            entry.SelectedPlayTimeSource = PlayTimeSource.Pc;
        }
        // A platform stays chosen while the app plays, unless its hours only began after the choice.
        else if (sessions.All(session => session.StartedAt >= at))
        {
            entry.SelectedPlayTimeSource = PlayTimeSource.Pc;
        }
    }
}
