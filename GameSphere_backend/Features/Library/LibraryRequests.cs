using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Library;

/// <summary>The only fields a user can write in a library entry.</summary>
public sealed class LibraryEntryRequest : IValidatableObject
{
    [Required, StringLength(LibraryEntry.MaxTitleLength)]
    public string? Title { get; set; }

    [StringLength(LibraryEntry.MaxDescriptionLength)]
    public string? Description { get; set; }

    [Required]
    public List<string>? Genres { get; set; } = [];

    public DateOnly? ReleaseDate { get; set; }

    [EnumDataType(typeof(CardColor))]
    public CardColor CardColor { get; set; }

    [EnumDataType(typeof(GameStatus))]
    public GameStatus Status { get; set; }

    /// <summary>The game chosen in the catalogue. The server gets its cover, so no address comes from the user.</summary>
    [Range(1, int.MaxValue)]
    public int? CatalogId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // PostgreSQL text cannot hold a null character.
        if (Title!.Contains('\0') || Description?.Contains('\0') == true)
        {
            yield return new ValidationResult("The text has invalid characters.");
        }

        if (Genres!.Any(genre => genre is null || !GameGenres.All.Contains(genre)) || Genres!.Distinct().Count() != Genres!.Count)
        {
            yield return new ValidationResult("The genres are invalid.");
        }
    }
}

public sealed class LibraryQuery : IValidatableObject
{
    private const int MaxPage = 10_000;

    [StringLength(LibraryEntry.MaxTitleLength)]
    public string? Search { get; set; }

    [EnumDataType(typeof(GameStatus))]
    public GameStatus? Status { get; set; }

    public string? Genre { get; set; }

    [EnumDataType(typeof(LibrarySort))]
    public LibrarySort Sort { get; set; }

    [Range(1, MaxPage)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 50;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Search?.Contains('\0') == true || (Genre is not null && !GameGenres.All.Contains(Genre)))
        {
            yield return new ValidationResult("The filter is invalid.");
        }
    }
}

public sealed class SetStatusRequest
{
    [Required, EnumDataType(typeof(GameStatus))]
    public GameStatus? Status { get; set; }
}

public sealed class SetColorRequest
{
    [Required, EnumDataType(typeof(CardColor))]
    public CardColor? Color { get; set; }
}

public sealed class ReviewRequest : IValidatableObject
{
    [Required, Range(0, LibraryEntry.MaxReviewScore)]
    public int? Score { get; set; }

    [StringLength(LibraryEntry.MaxReviewLength)]
    public string? Text { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Text?.Contains('\0') == true)
        {
            yield return new ValidationResult("The text has invalid characters.");
        }
    }
}

public sealed class SetPlayTimeRequest
{
    [Required, Range(0, PlayTimeRecord.MaxMinutes)]
    public int? Minutes { get; set; }
}

public sealed class SelectPlayTimeRequest
{
    [Required]
    public PlayTimeSource? Source { get; set; }
}
