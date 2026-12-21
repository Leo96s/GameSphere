using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Saves;

public sealed class SaveMetricConfiguration : IEntityTypeConfiguration<SaveMetric>
{
    public void Configure(EntityTypeBuilder<SaveMetric> builder)
    {
        builder.HasKey(metric => new { metric.SaveFileId, metric.Key });
        builder.Property(metric => metric.Key).HasMaxLength(SaveMetric.MaxKeyLength);
        builder.HasOne(metric => metric.SaveFile).WithMany(save => save.Metrics).HasForeignKey(metric => metric.SaveFileId).OnDelete(DeleteBehavior.Cascade);
    }
}
