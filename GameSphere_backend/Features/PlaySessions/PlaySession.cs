using GameSphere_backend.Features.Library;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.PlaySessions;

/// <summary>One time that a game was open in a PC.</summary>
public sealed class PlaySession
{
    public int Id { get; set; }

    public int LibraryEntryId { get; set; }

    /// <summary>Chosen by the app, so that sending the session again does not count it again.</summary>
    public Guid Key { get; set; }

    public DateTime StartedAt { get; set; }

    /// <summary>The whole time of the session at the last report that counted.</summary>
    public int Minutes { get; set; }

}

public sealed class PlaySessionConfiguration : IEntityTypeConfiguration<PlaySession>
{
    public void Configure(EntityTypeBuilder<PlaySession> builder)
    {
        builder.HasOne<LibraryEntry>().WithMany().HasForeignKey(session => session.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(session => new { session.LibraryEntryId, session.Key }).IsUnique();
    }
}
