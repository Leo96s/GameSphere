namespace GameSphere_backend.Features.Saves;

/// <summary>One number read from a save, such as the deepest dive.</summary>
public sealed class SaveMetric
{
    public const int MaxKeyLength = 40;

    public int SaveFileId { get; set; }

    public SaveFile? SaveFile { get; set; }

    public required string Key { get; set; }

    public long Value { get; set; }
}
