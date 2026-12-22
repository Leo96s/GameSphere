using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Library;

public sealed class CoverOptions
{
    public const string Section = "Covers";

    [Range(1, CoverController.RequestLimit)]
    public long MaxFileBytes { get; set; } = 5 * 1024 * 1024;
}
