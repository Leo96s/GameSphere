namespace GameSphere_backend.Interfaces;

/// <summary>An email with a reply address and, optionally, one file.</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody, string ReplyTo, EmailAttachment? Attachment = null);

public sealed class EmailAttachment(string fileName, string contentType, MemoryStream data)
{
    public string FileName { get; } = fileName;

    public string ContentType { get; } = contentType;

    /// <summary>Sent from here, so a large file is not kept twice.</summary>
    public MemoryStream Data { get; } = data;

    /// <summary>A copy of the file.</summary>
    public byte[] Content => Data.ToArray();
}

public enum EmailDelivery
{
    Sent,
    /// <summary>The email certainly did not leave.</summary>
    Refused,
    /// <summary>It took too long or the connection was lost, so the email may have left.</summary>
    Unconfirmed,
}
