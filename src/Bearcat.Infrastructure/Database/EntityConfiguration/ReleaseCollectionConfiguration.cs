using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bearcat.Infrastructure.Database.EntityConfiguration;

public class ReleaseCollectionConfiguration : IEntityTypeConfiguration<ReleaseCollection>
{
    public void Configure(EntityTypeBuilder<ReleaseCollection> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.ReleaseContentType).IsRequired();
        builder.Property(c => c.ReleaseGroupId).IsRequired();
        builder.Property(c => c.Key).IsRequired().HasMaxLength(500);
        builder.Property(c => c.Name).IsRequired().HasMaxLength(500);
        builder.Property(c => c.PrimaryLanguageCode).HasMaxLength(2).IsRequired(false);
        builder.Property(c => c.CreatedAt).IsRequired().HasPrecision(4);
        builder.Property(c => c.MetadataCheckedAt).HasPrecision(4).IsRequired(false);
        builder.Property(c => c.UploadsPostedAt).HasPrecision(4).IsRequired(false);
        builder.Property(c => c.PostQueueRequeuedAt).HasPrecision(4).IsRequired(false);
        builder.Property(c => c.OnlineState).IsRequired();

        builder.HasIndex(c => c.Key).IsUnique();
        builder.HasIndex(c => c.OnlineState);
        builder.HasIndex(c => new { c.CreatedAt, c.Id }).IsDescending();
        builder.HasIndex(c => new { c.Name, c.Id });

        builder
            .HasOne(c => c.ReleaseGroup)
            .WithMany()
            .HasForeignKey(c => c.ReleaseGroupId)
            .HasPrincipalKey(g => g.Id)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasMany(c => c.Releases)
            .WithOne(r => r.ReleaseCollection)
            .HasForeignKey(r => r.ReleaseCollectionId)
            .HasPrincipalKey(c => c.Id)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
