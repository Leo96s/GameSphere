using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GameSphere_backend.Features.Contact;

[JsonConverter(typeof(JsonStringEnumConverter<ContactSubject>))]
public enum ContactSubject
{
    [JsonStringEnumMemberName("save")] Save,
    [JsonStringEnumMemberName("bug")] Bug,
    [JsonStringEnumMemberName("suggestion")] Suggestion,
}

/// <summary>A message to the owner of the site.</summary>
public sealed class ContactRequest : IValidatableObject
{
    public const int MinMessageLength = 10;
    public const int MaxMessageLength = 2000;

    [Required, EnumDataType(typeof(ContactSubject))]
    public ContactSubject? Subject { get; set; }

    public int? GameId { get; set; }

    public int? SaveId { get; set; }

    [Required]
    public string? Message { get; set; }

    /// <summary>Only with the permission of the person.</summary>
    public bool IncludeSave { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Message!.Trim().Length is < MinMessageLength or > MaxMessageLength)
        {
            yield return new ValidationResult("The message has an invalid length.");
        }

        var isAboutSave = Subject == ContactSubject.Save;
        if (isAboutSave ? GameId is null : GameId is not null || SaveId is not null || IncludeSave)
        {
            yield return new ValidationResult("The game does not match the subject.");
        }

        if (IncludeSave && SaveId is null)
        {
            yield return new ValidationResult("There is no save to include.");
        }
    }
}
