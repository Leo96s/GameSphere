using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;

namespace GameSphere_backend.Features.Saves;

/// <summary>The reader says where the metrics came from. Null means that there is no reader for this save yet.</summary>
public record SaveFileDto(
    int Id,
    int Version,
    string FileName,
    long SizeBytes,
    DateTime UploadedAt,
    string? Reader,
    IReadOnlyDictionary<string, long> Metrics)
{
    public static SaveFileDto From(SaveFile save) => new(
        save.Id,
        save.Version,
        save.FileName,
        save.SizeBytes,
        save.UploadedAt,
        save.ReaderId,
        save.Metrics.ToDictionary(metric => metric.Key, metric => metric.Value));
}

/// <summary>A new save and the achievements that it completed.</summary>
public sealed record UploadedSaveDto : SaveFileDto
{
    public UploadedSaveDto(SaveFileDto save, IReadOnlyList<AchievementDto> unlocked) : base(save) => Unlocked = unlocked;

    public IReadOnlyList<AchievementDto> Unlocked { get; }
}

/// <summary>The game title is null when the user has to choose the game.</summary>
public sealed record SaveIdentityDto(string? GameTitle, string? Reader, IReadOnlyDictionary<string, long> Metrics)
{
    public static SaveIdentityDto From(SaveReading? reading) =>
        new(reading?.GameTitle, reading?.ReaderId, reading?.Metrics ?? new Dictionary<string, long>());
}

public sealed record SaveContent(Stream Content, string FileName);

public sealed record GameStorageDto(int GameId, string Title, long Bytes);

public sealed record StorageDto(long UsedBytes, long QuotaBytes, IReadOnlyList<GameStorageDto> Games);
