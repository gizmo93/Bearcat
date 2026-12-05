using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bearcat.Infrastructure.Database.EntityConfiguration;

public class ReleaseExternalSubtitleConfiguration
    : IEntityTypeConfiguration<ReleaseExternalSubtitle>
{
    public void Configure(EntityTypeBuilder<ReleaseExternalSubtitle> builder)
    {
        builder.HasKey(subtitle => subtitle.Id);

        builder.Property(subtitle => subtitle.ReleaseId).IsRequired();
        builder.Property(subtitle => subtitle.RelativePath).IsRequired().HasMaxLength(1000);
        builder.Property(subtitle => subtitle.Language).IsRequired(false);

        builder.HasIndex(subtitle => subtitle.ReleaseId);
    }
}
