using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Saves;

public sealed class SaveOptions
{
    public const string Section = "Saves";

    /// <summary>Folder for the save files. Must stay outside the public web root.</summary>
    [Required]
    public string StoragePath { get; set; } = string.Empty;

    [Range(1, SaveFilesController.RequestLimit)]
    public long MaxFileBytes { get; set; } = 50 * 1024 * 1024;

    /// <summary>Quota for accounts without a value of their own.</summary>
    [Range(1, long.MaxValue)]
    public long DefaultQuotaBytes { get; set; } = 1024L * 1024 * 1024;

    [Range(1, 1000)]
    public int MaxVersions { get; set; } = 10;
}
