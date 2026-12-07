using Bearcat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Bearcat.Infrastructure.Database;

public interface IBearcatReadDbContext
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
    public DbSet<Archive> Archives { get; set; }
    public DbSet<ArchiveConfig> ArchiveConfigs { get; set; }
    public DbSet<AdditionalArchiveContent> AdditionalArchiveContents { get; set; }
    public DbSet<ArchiveStorageFolder> ArchiveStorageFolders { get; set; }
    public DbSet<ArchiveFile> ArchiveFiles { get; set; }
    public DbSet<Upload> Uploads { get; set; }
    public DbSet<UploadConfig> UploadConfigs { get; set; }
    public DbSet<UploadedFile> UploadedFiles { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<TelegramConfiguration> TelegramConfigurations { get; set; }
    public DbSet<TelegramDelivery> TelegramDeliveries { get; set; }
    public DbSet<LinkCrypterRegistration> LinkCrypterRegistrations { get; set; }
    public DbSet<UploadConfigLinkCrypter> UploadConfigLinkCrypters { get; set; }
    public DbSet<LinkCrypterContainer> LinkCrypterContainers { get; set; }
    public DbSet<LinkCrypterContainerSourceUpload> LinkCrypterContainerSourceUploads { get; set; }
    public DbSet<LinkCrypterImport> LinkCrypterImports { get; set; }
    public DbSet<LinkCrypterImportHosterRegistration> LinkCrypterImportHosterRegistrations { get; set; }
    public DbSet<LinkCrypterImportContainer> LinkCrypterImportContainers { get; set; }
    public DbSet<ApplicationConfigurationOverride> ApplicationConfigurationOverrides { get; set; }
    public DbSet<NfoDatabaseRegistration> NfoDatabaseRegistrations { get; set; }
    public DbSet<ReleaseInfo> ReleaseInfos { get; set; }
    public DbSet<ReleaseNfo> ReleaseNfos { get; set; }
    public DbSet<ReleaseExternalInfo> ReleaseExternalInfos { get; set; }
    public DbSet<ReleaseExternalIdentifier> ReleaseExternalIdentifiers { get; set; }
    public DbSet<ReleaseMetadata> ReleaseMetadata { get; set; }
    public DbSet<MediaDatabaseRegistration> MediaDatabaseRegistrations { get; set; }
    public DbSet<ReleaseCollectionMetadata> ReleaseCollectionMetadata { get; set; }
    public DbSet<ReleaseMediaFile> ReleaseMediaFiles { get; set; }
    public DbSet<ReleaseExternalSubtitle> ReleaseExternalSubtitles { get; set; }
    public DbSet<ReleaseScreenshot> ReleaseScreenshots { get; set; }
    public DbSet<ReleaseFolderObservation> ReleaseFolderObservations { get; set; }
    public DbSet<ReleaseFolderAutomationIgnoredFolder> ReleaseFolderAutomationIgnoredFolders { get; set; }
    public DbSet<QualityProfile> QualityProfiles { get; set; }
    public DbSet<QualityCheckRule> QualityCheckRules { get; set; }
    public DbSet<ReleaseQualityIssue> ReleaseQualityIssues { get; set; }
    public DbSet<ForumPostingRule> ForumPostingRules { get; set; }
    public DbSet<RemoteSourceRegistration> RemoteSourceRegistrations { get; set; }
    public DbSet<RemoteSourceAutomation> RemoteSourceAutomations { get; set; }
    public DbSet<RemoteSourceDownload> RemoteSourceDownloads { get; set; }
    public DbSet<ProxyServer> ProxyServers { get; set; }
    public DbSet<ProxyCategoryDefault> ProxyCategoryDefaults { get; set; }
    public DbSet<HosterAccountPool> HosterAccountPools { get; set; }
    public DbSet<HosterAccountPoolMember> HosterAccountPoolMembers { get; set; }
    public DbSet<UploadCompletionActionRegistration> UploadCompletionActionRegistrations { get; set; }
    public DbSet<UploadCompletionActionExecution> UploadCompletionActionExecutions { get; set; }
    public DatabaseFacade Database { get; }
}
