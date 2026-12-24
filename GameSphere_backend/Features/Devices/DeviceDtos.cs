using System.ComponentModel.DataAnnotations;

namespace GameSphere_backend.Features.Devices;

public sealed class StartPairingRequest : IValidatableObject
{
    [Required, StringLength(Device.MaxNameLength)]
    public string? Name { get; set; }

    [Required, AllowedValues("windows", "linux")]
    public string? Platform { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Name!.Any(char.IsControl))
        {
            yield return new ValidationResult("The name has invalid characters.");
        }
    }
}

public sealed class PairingTokenRequest
{
    [Required, StringLength(100)]
    public string? DeviceCode { get; set; }
}

public sealed record PairingStartedDto(string DeviceCode, string UserCode, int ExpiresInSeconds, int IntervalSeconds);

public sealed record PairingDto(string Name, string Platform, DateTime CreatedAt);

public sealed record DeviceTokenDto(string Token);

public sealed record DeviceDto(int Id, string Name, string Platform, DateTime CreatedAt, DateTime LastUsedAt);

/// <summary>Who the PC belongs to, so that the app can show it.</summary>
public sealed record DeviceAccountDto(string FirstName, string? LastName);

/// <summary>The PC that asks. Only this answer has the account: the list of PCs does not.</summary>
public sealed record CurrentDeviceDto(
    int Id, string Name, string Platform, DateTime CreatedAt, DateTime LastUsedAt, DeviceAccountDto Account);
