using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bearcat.Infrastructure.Database.EntityConfiguration;

public class UploadConfigLinkCrypterTemplateConfiguration
    : IEntityTypeConfiguration<UploadConfigLinkCrypterTemplate>
{
    public void Configure(EntityTypeBuilder<UploadConfigLinkCrypterTemplate> builder)
    {
        builder.HasKey(l => l.Id);
        builder.Property(l => l.UploadConfigTemplateId).IsRequired();
        builder.Property(l => l.LinkCrypterRegistrationId).IsRequired();
        builder.Property(l => l.ContainerScope).IsRequired();
        builder.Property(l => l.Password).IsRequired(false).HasMaxLength(100);
        builder.Property(l => l.EnableCaptcha).IsRequired();
        builder.Property(l => l.EnableContainerDownload).IsRequired();
        builder.Property(l => l.EnableClickAndLoad).IsRequired();

        builder
            .HasOne(l => l.LinkCrypterRegistration)
            .WithMany()
            .HasForeignKey(l => l.LinkCrypterRegistrationId)
            .HasPrincipalKey(r => r.Id)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(l => l.UploadConfigTemplateId);

        builder
            .HasIndex(
                l => new { l.UploadConfigTemplateId, l.LinkCrypterRegistrationId },
                "IX_UploadConfigLinkCrypterTemplates_CollectionRegistration"
            )
            .HasDatabaseName("IX_UploadConfigLinkCrypterTemplates_CollectionRegistration")
            .IsUnique()
            .HasFilter($"\"ContainerScope\" = {(int)LinkCrypterContainerScope.ReleaseCollection}");

        builder
            .HasIndex(
                l => new { l.UploadConfigTemplateId, l.LinkCrypterRegistrationId },
                "IX_UploadConfigLinkCrypterTemplates_NonCollectionRegistration"
            )
            .HasDatabaseName("IX_UploadConfigLinkCrypterTemplates_NonCollectionRegistration")
            .IsUnique()
            .HasFilter($"\"ContainerScope\" <> {(int)LinkCrypterContainerScope.ReleaseCollection}");
    }
}
