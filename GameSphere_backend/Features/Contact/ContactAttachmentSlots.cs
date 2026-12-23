namespace GameSphere_backend.Features.Contact;

/// <summary>Attachments are held in memory until they are sent, so only a few go at the same time.</summary>
public sealed class ContactAttachmentSlots
{
    public SemaphoreSlim Free { get; } = new(2);

    /// <summary>How long a message waits for its turn.</summary>
    public TimeSpan WaitLimit { get; set; } = TimeSpan.FromSeconds(5);
}
