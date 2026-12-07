using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database;

public sealed class BearcatDbContext : DbContext, IBearcatReadDbContext, IBearcatWriteDbContext
{
    public BearcatDbContext(DbContextOptions<BearcatDbContext> options)
        : base(options) { }

    public DbSet<HosterRegistration> HosterRegistrations { get; set; } = null!;

    public DbSet<ImageHosterRegistration> ImageHosterRegistrations { get; set; } = null!;

    public DbSet<DistributionSiteRegistration> DistributionSiteRegistrations { get; set; } = null!;

    public DbSet<ImageUploadConfig> ImageUploadConfigs { get; set; } = null!;

    public DbSet<PostedLocation> PostedLocations { get; set; } = null!;

    public DbSet<ForumPostingFailure> ForumPostingFailures { get; set; } = null!;

    public DbSet<ForumPostingActivity> ForumPostingActivities { get; set; } = null!;

    public DbSet<ImageUpload> ImageUploads { get; set; } = null!;

    public DbSet<ImageUploadUrl> ImageUploadUrls { get; set; } = null!;

    public DbSet<ImageUploadConfigTemplate> ImageUploadConfigTemplates { get; set; } = null!;

    public DbSet<CollectionImageUploadConfigTemplate> CollectionImageUploadConfigTemplates { get; set; } =
        null!;

    public DbSet<BackgroundTaskState> BackgroundTaskStates { get; set; } = null!;

    public DbSet<Release> Releases { get; set; } = null!;

    public DbSet<ReleaseCollection> ReleaseCollections { get; set; } = null!;

    public DbSet<CollectionUploadSlot> CollectionUploadSlots { get; set; } = null!;

    public DbSet<ReleaseTemplate> ReleaseTemplates { get; set; } = null!;

    public DbSet<ForumPostTemplate> ForumPostTemplates { get; set; } = null!;

    public DbSet<ReleaseFolderAutomation> ReleaseFolderAutomations { get; set; } = null!;

    public DbSet<ArchiveConfigTemplate> ArchiveConfigTemplates { get; set; } = null!;

    public DbSet<UploadConfigTemplate> UploadConfigTemplates { get; set; } = null!;

    public DbSet<UploadConfigLinkCrypterTemplate> UploadConfigLinkCrypterTemplates { get; set; } =
        null!;

    public DbSet<ReleaseGroup> ReleaseGroups { get; set; } = null!;

    public DbSet<Archive> Archives { get; set; } = null!;

    public DbSet<ArchiveConfig> ArchiveConfigs { get; set; } = null!;

    public DbSet<AdditionalArchiveContent> AdditionalArchiveContents { get; set; } = null!;

    public DbSet<ArchiveStorageFolder> ArchiveStorageFolders { get; set; } = null!;

    public DbSet<ArchiveFile> ArchiveFiles { get; set; } = null!;

    public DbSet<Upload> Uploads { get; set; } = null!;

    public DbSet<UploadConfig> UploadConfigs { get; set; } = null!;

    public DbSet<UploadedFile> UploadedFiles { get; set; } = null!;

    public DbSet<Notification> Notifications { get; set; } = null!;

    public DbSet<TelegramConfiguration> TelegramConfigurations { get; set; } = null!;

    public DbSet<TelegramDelivery> TelegramDeliveries { get; set; } = null!;

    public DbSet<LinkCrypterRegistration> LinkCrypterRegistrations { get; set; } = null!;

    public DbSet<UploadConfigLinkCrypter> UploadConfigLinkCrypters { get; set; } = null!;

    public DbSet<LinkCrypterContainer> LinkCrypterContainers { get; set; } = null!;

    public DbSet<LinkCrypterContainerSourceUpload> LinkCrypterContainerSourceUploads { get; set; } =
        null!;

    public DbSet<LinkCrypterImport> LinkCrypterImports { get; set; } = null!;

    public DbSet<LinkCrypterImportHosterRegistration> LinkCrypterImportHosterRegistrations { get; set; } =
        null!;

    public DbSet<LinkCrypterImportContainer> LinkCrypterImportContainers { get; set; } = null!;

    public DbSet<ApplicationConfigurationOverride> ApplicationConfigurationOverrides { get; set; } =
        null!;

    public DbSet<NfoDatabaseRegistration> NfoDatabaseRegistrations { get; set; } = null!;

    public DbSet<ReleaseInfo> ReleaseInfos { get; set; } = null!;

    public DbSet<ReleaseNfo> ReleaseNfos { get; set; } = null!;

    public DbSet<ReleaseExternalInfo> ReleaseExternalInfos { get; set; } = null!;

    public DbSet<ReleaseExternalIdentifier> ReleaseExternalIdentifiers { get; set; } = null!;

    public DbSet<ReleaseMetadata> ReleaseMetadata { get; set; } = null!;

    public DbSet<MediaDatabaseRegistration> MediaDatabaseRegistrations { get; set; } = null!;

    public DbSet<ReleaseCollectionMetadata> ReleaseCollectionMetadata { get; set; } = null!;

    public DbSet<ReleaseMediaFile> ReleaseMediaFiles { get; set; } = null!;

    public DbSet<ReleaseExternalSubtitle> ReleaseExternalSubtitles { get; set; } = null!;

    public DbSet<ReleaseScreenshot> ReleaseScreenshots { get; set; } = null!;

    public DbSet<ReleaseClassification> ReleaseClassifications { get; set; } = null!;

    public DbSet<ReleaseFolderObservation> ReleaseFolderObservations { get; set; } = null!;

    public DbSet<ReleaseFolderAutomationIgnoredFolder> ReleaseFolderAutomationIgnoredFolders { get; set; } =
        null!;

    public DbSet<QualityProfile> QualityProfiles { get; set; } = null!;

    public DbSet<QualityCheckRule> QualityCheckRules { get; set; } = null!;

    public DbSet<ReleaseQualityIssue> ReleaseQualityIssues { get; set; } = null!;

    public DbSet<ForumPostingRule> ForumPostingRules { get; set; } = null!;

    public DbSet<RemoteSourceRegistration> RemoteSourceRegistrations { get; set; } = null!;

    public DbSet<RemoteSourceAutomation> RemoteSourceAutomations { get; set; } = null!;

    public DbSet<RemoteSourceDownload> RemoteSourceDownloads { get; set; } = null!;

    public DbSet<ProxyServer> ProxyServers { get; set; } = null!;

    public DbSet<ProxyCategoryDefault> ProxyCategoryDefaults { get; set; } = null!;

    public DbSet<HosterAccountPool> HosterAccountPools { get; set; } = null!;

    public DbSet<HosterAccountPoolMember> HosterAccountPoolMembers { get; set; } = null!;

    public DbSet<UploadCompletionActionRegistration> UploadCompletionActionRegistrations { get; set; } =
        null!;

    public DbSet<UploadCompletionActionExecution> UploadCompletionActionExecutions { get; set; } =
        null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BearcatDbContext).Assembly);

        if (Database.IsSqlite())
        {
            ResetJsonbColumnTypes(modelBuilder);
        }

        base.OnModelCreating(modelBuilder);
    }

    private static void ResetJsonbColumnTypes(ModelBuilder modelBuilder)
    {
        var jsonbProperties = modelBuilder
            .Model.GetEntityTypes()
            .SelectMany(entityType => entityType.GetProperties())
            .Where(property => property.GetColumnType() == "jsonb")
            .ToList();

        foreach (var property in jsonbProperties)
        {
            property.SetColumnType(null);
        }
    }
}
