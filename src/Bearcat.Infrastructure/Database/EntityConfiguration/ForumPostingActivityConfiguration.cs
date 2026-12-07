using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bearcat.Infrastructure.Database.EntityConfiguration;

public class ForumPostingActivityConfiguration : IEntityTypeConfiguration<ForumPostingActivity>
{
    public void Configure(EntityTypeBuilder<ForumPostingActivity> builder)
    {
        builder.HasKey(activity => activity.Id);
        builder.Property(activity => activity.Id);
        builder.Property(activity => activity.OccurredAt).HasPrecision(4).IsRequired();
        builder.Property(activity => activity.ReleaseId).IsRequired(false);
        builder.Property(activity => activity.ReleaseCollectionId).IsRequired(false);
        builder.Property(activity => activity.EntityName).HasMaxLength(500).IsRequired();
        builder.Property(activity => activity.DistributionSiteRegistrationId).IsRequired(false);
        builder
            .Property(activity => activity.DistributionSiteRegistrationName)
            .HasMaxLength(100)
            .IsRequired(false);
        builder.Property(activity => activity.Kind).IsRequired();
        builder.Property(activity => activity.Trigger).IsRequired();
        builder.Property(activity => activity.Url).HasMaxLength(2000).IsRequired(false);
        builder
            .Property(activity => activity.ForumPostingRuleName)
            .HasMaxLength(200)
            .IsRequired(false);
        builder.Property(activity => activity.TargetPath).HasMaxLength(500).IsRequired(false);
        builder.Property(activity => activity.ErrorMessage).HasMaxLength(2000).IsRequired(false);

        builder.HasIndex(activity => activity.OccurredAt);

        builder
            .HasOne(activity => activity.Release)
            .WithMany()
            .HasForeignKey(activity => activity.ReleaseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder
            .HasOne(activity => activity.ReleaseCollection)
            .WithMany()
            .HasForeignKey(activity => activity.ReleaseCollectionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder
            .HasOne(activity => activity.DistributionSiteRegistration)
            .WithMany()
            .HasForeignKey(activity => activity.DistributionSiteRegistrationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
