namespace GameSphere_backend.Features.Saves;

public sealed record SaveFileDto(int Id, int Version, string FileName, long SizeBytes, DateTime UploadedAt)
{
    public static SaveFileDto From(SaveFile save) => new(save.Id, save.Version, save.FileName, save.SizeBytes, save.UploadedAt);
}

public sealed record SaveContent(Stream Content, string FileName);

public sealed record GameStorageDto(int GameId, string Title, long Bytes);

public sealed record StorageDto(long UsedBytes, long QuotaBytes, IReadOnlyList<GameStorageDto> Games);
