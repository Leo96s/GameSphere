using System.ComponentModel.DataAnnotations;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.InstalledGames;

/// <summary>A game that the app found installed in a PC.</summary>
public class InstalledGame : IValidatableObject
{
    [Required, StringLength(LibraryEntry.MaxTitleLength)]
    public string? Title { get; set; }

    [Range(1, int.MaxValue)]
    public int? SteamAppId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Title!.Any(char.IsControl))
        {
            yield return new ValidationResult("The title has invalid characters.");
        }
    }
}

public sealed class ImportedGame : InstalledGame
{
    [Range(1, int.MaxValue)]
    public int? CatalogId { get; set; }

    /// <summary>The time that the PC knows the game was played.</summary>
    [Range(0, PlayTimeRecord.MaxMinutes)]
    public int? Minutes { get; set; }
}

public sealed class MatchInstalledRequest : IValidatableObject
{
    public const int MaxGames = 20;

    [Required, MaxLength(MaxGames)]
    public List<InstalledGame>? Games { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Games!.Any(game => game is null))
        {
            yield return new ValidationResult("The list of games is invalid.");
        }
    }
}

public sealed class ImportInstalledRequest : IValidatableObject
{
    public const int MaxGames = 50;

    [Required, MaxLength(MaxGames)]
    public List<ImportedGame>? Games { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Games!.Any(game => game is null))
        {
            yield return new ValidationResult("The list of games is invalid.");
        }
    }
}

public sealed record CatalogMatchDto(int CatalogId, string Title, string? CoverUrl, int? ReleaseYear);

public sealed record InstalledMatchDto(int? GameId, CatalogMatchDto? Match, IReadOnlyList<CatalogMatchDto> Candidates);

public sealed record InstalledImportDto(int GameId, bool IsNew);
