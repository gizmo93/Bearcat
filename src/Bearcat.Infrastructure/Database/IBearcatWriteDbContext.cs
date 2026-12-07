using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Bearcat.Infrastructure.Database;

public interface IBearcatWriteDbContext
{
    public DbSet<HosterRegistration> HosterRegistrations { get; set; }
    public DbSet<ImageHosterRegistration> ImageHosterRegistrations { get; set; }
    public DbSet<DistributionSiteRegistration> DistributionSiteRegistrations { get; set; }
    public DbSet<ImageUploadConfig> ImageUploadConfigs { get; set; }
    public DbSet<PostedLocation> PostedLocations { get; set; }
    public DbSet<ForumPostingFailure> ForumPostingFailures { get; set; }
    public DbSet<ForumPostingActivity> ForumPostingActivities { get; set; }
    public DbSet<ImageUpload> ImageUploads { get; set; }
    public DbSet<ImageUploadUrl> ImageUploadUrls { get; set; }
    public DbSet<ImageUploadConfigTemplate> ImageUploadConfigTemplates { get; set; }
    public DbSet<CollectionImageUploadConfigTemplate> CollectionImageUploadConfigTemplates { get; set; }
    public DbSet<BackgroundTaskState> BackgroundTaskStates { get; set; }
    public DbSet<Release> Releases { get; set; }
    public DbSet<ReleaseCollection> ReleaseCollections { get; set; }
    public DbSet<CollectionUploadSlot> CollectionUploadSlots { get; set; }
    public DbSet<ReleaseTemplate> ReleaseTemplates { get; set; }
    public DbSet<ForumPostTemplate> ForumPostTemplates { get; set; }
    public DbSet<ReleaseFolderAutomation> ReleaseFolderAutomations { get; set; }
    public DbSet<ArchiveConfigTemplate> ArchiveConfigTemplates { get; set; }
    public DbSet<UploadConfigTemplate> UploadConfigTemplates { get; set; }
    public DbSet<UploadConfigLinkCrypterTemplate> UploadConfigLinkCrypterTemplates { get; set; }
    public DbSet<ReleaseGroup> ReleaseGroups { get; set; }
    DbSet<Archive> Archives { get; set; }
    DbSet<ArchiveConfig> ArchiveConfigs { get; set; }
    DbSet<AdditionalArchiveContent> AdditionalArchiveContents { get; set; }
    DbSet<ArchiveStorageFolder> ArchiveStorageFolders { get; set; }
    DbSet<ArchiveFile> ArchiveFiles { get; set; }
    DbSet<Upload> Uploads { get; set; }
    DbSet<UploadConfig> UploadConfigs { get; set; }
    DbSet<UploadedFile> UploadedFiles { get; set; }
    DbSet<Notification> Notifications { get; set; }
    DbSet<TelegramConfiguration> TelegramConfigurations { get; set; }
    DbSet<TelegramDelivery> TelegramDeliveries { get; set; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    EntityEntry Add(object entity);

    EntityEntry Remove(object entity);

    EntityEntry Entry(object entity);

    ChangeTracker ChangeTracker { get; }

    DatabaseFacade Database { get; }
    DbSet<LinkCrypterRegistration> LinkCrypterRegistrations { get; set; }
    DbSet<UploadConfigLinkCrypter> UploadConfigLinkCrypters { get; set; }
    DbSet<LinkCrypterContainer> LinkCrypterContainers { get; set; }
    DbSet<LinkCrypterContainerSourceUpload> LinkCrypterContainerSourceUploads { get; set; }
    DbSet<LinkCrypterImport> LinkCrypterImports { get; set; }
    DbSet<LinkCrypterImportHosterRegistration> LinkCrypterImportHosterRegistrations { get; set; }
    DbSet<LinkCrypterImportContainer> LinkCrypterImportContainers { get; set; }
    DbSet<ApplicationConfigurationOverride> ApplicationConfigurationOverrides { get; set; }
    DbSet<NfoDatabaseRegistration> NfoDatabaseRegistrations { get; set; }
    DbSet<ReleaseInfo> ReleaseInfos { get; set; }
    DbSet<ReleaseNfo> ReleaseNfos { get; set; }
    DbSet<ReleaseExternalInfo> ReleaseExternalInfos { get; set; }
    DbSet<ReleaseExternalIdentifier> ReleaseExternalIdentifiers { get; set; }
    DbSet<ReleaseMetadata> ReleaseMetadata { get; set; }
    DbSet<MediaDatabaseRegistration> MediaDatabaseRegistrations { get; set; }
    DbSet<ReleaseCollectionMetadata> ReleaseCollectionMetadata { get; set; }
    DbSet<ReleaseMediaFile> ReleaseMediaFiles { get; set; }
    DbSet<ReleaseExternalSubtitle> ReleaseExternalSubtitles { get; set; }
    DbSet<ReleaseScreenshot> ReleaseScreenshots { get; set; }
    DbSet<ReleaseClassification> ReleaseClassifications { get; set; }
    DbSet<ReleaseFolderObservation> ReleaseFolderObservations { get; set; }
    DbSet<ReleaseFolderAutomationIgnoredFolder> ReleaseFolderAutomationIgnoredFolders { get; set; }
    DbSet<QualityProfile> QualityProfiles { get; set; }
    DbSet<QualityCheckRule> QualityCheckRules { get; set; }
    DbSet<ReleaseQualityIssue> ReleaseQualityIssues { get; set; }
    DbSet<ForumPostingRule> ForumPostingRules { get; set; }
    DbSet<RemoteSourceRegistration> RemoteSourceRegistrations { get; set; }
    DbSet<RemoteSourceAutomation> RemoteSourceAutomations { get; set; }
    DbSet<RemoteSourceDownload> RemoteSourceDownloads { get; set; }
    DbSet<ProxyServer> ProxyServers { get; set; }
    DbSet<ProxyCategoryDefault> ProxyCategoryDefaults { get; set; }
    DbSet<HosterAccountPool> HosterAccountPools { get; set; }
    DbSet<HosterAccountPoolMember> HosterAccountPoolMembers { get; set; }
    DbSet<UploadCompletionActionRegistration> UploadCompletionActionRegistrations { get; set; }
    DbSet<UploadCompletionActionExecution> UploadCompletionActionExecutions { get; set; }
}
