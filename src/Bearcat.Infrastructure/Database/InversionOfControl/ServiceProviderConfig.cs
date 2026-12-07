using Bearcat.Domain.Shared.ForumPostRendering;
using Bearcat.Domain.Shared.MediaMetadataResolution;
using Bearcat.Domain.Shared.QualityGate;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.FolderUsage.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.LocalFolders.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.RemoteSources.Downloading.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.RemoteSources.RawFiles.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.RemoteSources.ReleaseCreation.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.RemoteSources.Scanning.Repositories;
using Bearcat.Domain.UseCases.AutomateReleaseCreation.RemoteSources.VerificationAndExtraction.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;
using Bearcat.Domain.UseCases.CompactDatabase.Repositories;
using Bearcat.Domain.UseCases.Dashboard.Repositories;
using Bearcat.Domain.UseCases.DetectUnreadableSecrets.Repositories;
using Bearcat.Domain.UseCases.DownloadArchivesFromMirror.Repositories;
using Bearcat.Domain.UseCases.FirstStartSetup.Repositories;
using Bearcat.Domain.UseCases.ImportLinkCrypterContainers.Repositories;
using Bearcat.Domain.UseCases.ManageAdditionalArchiveContents.Repositories;
using Bearcat.Domain.UseCases.ManageApplicationConfigurations;
using Bearcat.Domain.UseCases.ManageArchiveConfigs;
using Bearcat.Domain.UseCases.ManageArchiveConfigs.PartSizeChange.Repositories;
using Bearcat.Domain.UseCases.ManageArchives.Repositories;
using Bearcat.Domain.UseCases.ManageArchiveStorageFolders.Repositories;
using Bearcat.Domain.UseCases.ManageBackgroundTasks.Repositories;
using Bearcat.Domain.UseCases.ManageDistributionSites.Repositories;
using Bearcat.Domain.UseCases.ManageForumPostingRules.Repositories;
using Bearcat.Domain.UseCases.ManageForumPostTemplates.Repositories;
using Bearcat.Domain.UseCases.ManageHosterAccountPools.Repositories;
using Bearcat.Domain.UseCases.ManageHosters.Repositories;
using Bearcat.Domain.UseCases.ManageImageHosters.Repositories;
using Bearcat.Domain.UseCases.ManageImageUploadConfigs.Repositories;
using Bearcat.Domain.UseCases.ManageImageUploads.Repositories;
using Bearcat.Domain.UseCases.ManageLinkCrypterContainers.Repositories;
using Bearcat.Domain.UseCases.ManageLinkCrypters.Repositories;
using Bearcat.Domain.UseCases.ManageMediaDatabases.Repositories;
using Bearcat.Domain.UseCases.ManageNfoDatabases.Repositories;
using Bearcat.Domain.UseCases.ManageNotifications.Repositories;
using Bearcat.Domain.UseCases.ManagePostedLocations.Repositories;
using Bearcat.Domain.UseCases.ManageProxyServers.Repositories;
using Bearcat.Domain.UseCases.ManageQualityProfiles.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseFolderAutomations.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseGroups.Repositories;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseScreenshots.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.Repositories;
using Bearcat.Domain.UseCases.ManageRemoteSourceAutomations.Repositories;
using Bearcat.Domain.UseCases.ManageRemoteSourceDownloads.Repositories;
using Bearcat.Domain.UseCases.ManageRemoteSources.Repositories;
using Bearcat.Domain.UseCases.ManageUploadCompletionActions.Repositories;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.Repositories;
using Bearcat.Domain.UseCases.ManageUploadConfigs.Repositories;
using Bearcat.Domain.UseCases.ManageUploads.Repositories;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.UseCases.ReplaceHosters.Repositories;
using Bearcat.Domain.UseCases.RunUploadCompletionActions.Repositories;
using Bearcat.Domain.UseCases.UpdateQueryPlannerStatistics.Repositories;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.Infrastructure.DistributionSites;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bearcat.Infrastructure.Database.InversionOfControl;

public static class ServiceProviderConfig
{
    extension(IServiceCollection services)
    {
        public void AddDatabase(IConfiguration configuration)
        {
            if (DatabaseConfiguration.GetProvider(configuration) == DatabaseProvider.Sqlite)
            {
                services.AddSqliteDbContext(configuration);
            }
            else
            {
                services.AddPostgresDbContext(configuration);
            }

            services.AddScoped<IBearcatWriteDbContext>(s =>
                s.GetRequiredService<BearcatDbContext>()
            );
            services.AddScoped<IBearcatReadDbContext>(s =>
            {
                var dbContext = s.GetRequiredService<BearcatDbContext>();
                dbContext.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
                return dbContext;
            });

            services.AddRepositories();

            services.AddScoped<IDistributionSessionRepository, DistributionSessionRepository>();
        }

        private void AddPostgresDbContext(IConfiguration configuration)
        {
            services.AddDbContext<BearcatDbContext>(
                builder =>
                    builder.UseBearcatPostgres(
                        DatabaseConfiguration.GetPostgresConnectionString(configuration)
                    ),
                ServiceLifetime.Transient
            );
        }

        private void AddSqliteDbContext(IConfiguration configuration)
        {
            var sqliteFilePath = DatabaseConfiguration.GetSqliteFilePath(configuration);
            Directory.CreateDirectory(Path.GetDirectoryName(sqliteFilePath)!);
            var connectionString = DatabaseConfiguration.CreateSqliteConnectionString(
                sqliteFilePath
            );

            services.AddDbContext<BearcatDbContext>(
                builder => builder.UseBearcatSqlite(connectionString),
                ServiceLifetime.Transient
            );

            services.AddScoped<
                IQueryPlannerStatisticsRepository,
                SqliteQueryPlannerStatisticsRepository
            >();
            services.AddScoped<IDatabaseCompactionRepository, SqliteDatabaseCompactionRepository>();
        }

        private void AddRepositories()
        {
            services.AddScoped<IDashboardReadRepository, DashboardReadRepository>();
            services.AddScoped<IHosterConfigurationReadRepository, HosterConfigurationRepository>();
            services.AddScoped<
                IImageHosterRegistrationReadRepository,
                ImageHosterRegistrationReadRepository
            >();
            services.AddScoped<IImageUploadConfigReadRepository, ImageUploadConfigReadRepository>();
            services.AddScoped<IPostedLocationReadRepository, PostedLocationReadRepository>();
            services.AddScoped<IPostedLocationWriteRepository, PostedLocationWriteRepository>();
            services.AddScoped<IAutoForumPostingRepository, AutoForumPostingRepository>();
            services.AddScoped<IForumPostingActivityRepository, ForumPostingActivityRepository>();
            services.AddScoped<
                IUploadCompletionActionRepository,
                UploadCompletionActionRepository
            >();
            services.AddScoped<
                IUploadCompletionActionStateReadRepository,
                UploadCompletionActionRepository
            >();
            services.AddScoped<
                IUploadCompletionActionRegistrationReadRepository,
                UploadCompletionActionRegistrationRepository
            >();
            services.AddScoped<
                IUploadCompletionActionRegistrationWriteRepository,
                UploadCompletionActionRegistrationRepository
            >();
            services.AddScoped<IBackgroundTaskStateReadRepository, BackgroundTaskStateRepository>();
            services.AddScoped<
                IBackgroundTaskStateWriteRepository,
                BackgroundTaskStateRepository
            >();
            services.AddScoped<
                IHosterConfigurationWriteRepository,
                HosterConfigurationRepository
            >();
            services.AddScoped<
                IImageHosterRegistrationWriteRepository,
                ImageHosterRegistrationWriteRepository
            >();
            services.AddScoped<
                IDistributionSiteRegistrationWriteRepository,
                DistributionSiteRegistrationWriteRepository
            >();
            services.AddScoped<
                IDistributionSiteRegistrationReadRepository,
                DistributionSiteRegistrationReadRepository
            >();
            services.AddScoped<
                IImageUploadConfigWriteRepository,
                ImageUploadConfigWriteRepository
            >();
            services.AddScoped<IImageUploadRepository, ImageUploadRepository>();
            services.AddScoped<IImageUploadReadRepository, ImageUploadReadRepository>();
            services.AddScoped<IReleaseWriteRepository, ReleaseWriteRepository>();
            services.AddScoped<IReleaseInfoRepository, ReleaseInfoRepository>();
            services.AddScoped<IMediaMetadataRepository, MediaMetadataRepository>();
            services.AddScoped<
                IReleaseScreenshotGenerationRepository,
                ReleaseScreenshotGenerationRepository
            >();
            services.AddScoped<IReleaseScreenshotReadRepository, ReleaseScreenshotReadRepository>();
            services.AddScoped<IReleaseClassificationRepository, ReleaseClassificationRepository>();
            services.AddScoped<IReleaseTemplateReadRepository, ReleaseTemplateRepository>();
            services.AddScoped<IReleaseTemplateWriteRepository, ReleaseTemplateRepository>();
            services.AddScoped<IForumPostTemplateReadRepository, ForumPostTemplateRepository>();
            services.AddScoped<IForumPostTemplateWriteRepository, ForumPostTemplateRepository>();
            services.AddScoped<
                IForumPostTemplatePreviewEntityReadRepository,
                ForumPostTemplatePreviewEntityReadRepository
            >();
            services.AddScoped<IForumPostingRuleReadRepository, ForumPostingRuleRepository>();
            services.AddScoped<IForumPostingRuleWriteRepository, ForumPostingRuleRepository>();
            services.AddScoped<IReleaseGroupReadRepository, ReleaseGroupRepository>();
            services.AddScoped<IReleaseGroupWriteRepository, ReleaseGroupRepository>();
            services.AddScoped<IQualityProfileReadRepository, QualityProfileRepository>();
            services.AddScoped<IQualityProfileWriteRepository, QualityProfileRepository>();
            services.AddScoped<IProxyServerReadRepository, ProxyServerRepository>();
            services.AddScoped<IProxyServerWriteRepository, ProxyServerRepository>();
            services.AddScoped<IHosterAccountPoolReadRepository, HosterAccountPoolRepository>();
            services.AddScoped<IHosterAccountPoolWriteRepository, HosterAccountPoolRepository>();
            services.AddScoped<IHosterReplacementRepository, HosterReplacementRepository>();
            services.AddScoped<
                IProxyCategoryDefaultReadRepository,
                ProxyCategoryDefaultRepository
            >();
            services.AddScoped<
                IProxyCategoryDefaultWriteRepository,
                ProxyCategoryDefaultRepository
            >();
            services.AddScoped<
                IAdditionalArchiveContentReadRepository,
                AdditionalArchiveContentRepository
            >();
            services.AddScoped<
                IAdditionalArchiveContentWriteRepository,
                AdditionalArchiveContentRepository
            >();
            services.AddScoped<
                IArchiveStorageFolderReadRepository,
                ArchiveStorageFolderRepository
            >();
            services.AddScoped<
                IArchiveStorageFolderWriteRepository,
                ArchiveStorageFolderRepository
            >();
            services.AddScoped<IArchiveCreationRepository, ArchiveCreationRepository>();
            services.AddScoped<IArchiveCleanupRepository, ArchiveCleanupRepository>();
            services.AddScoped<
                IArchiveFolderRelocationRepository,
                ArchiveFolderRelocationRepository
            >();
            services.AddScoped<
                IReleaseFolderRetirementRepository,
                ReleaseFolderRetirementRepository
            >();
            services.AddScoped<IArchiveRestoreRepository, ArchiveRestoreRepository>();
            services.AddScoped<IUploadFilesRepository, UploadFilesRepository>();
            services.AddScoped<IUploadStateRepository, UploadStateRepository>();
            services.AddScoped<
                IEmptyHosterFolderCleanupRepository,
                EmptyHosterFolderCleanupRepository
            >();
            services.AddScoped<INotificationRepository, NotificationRepository>();
            services.AddScoped<INotificationReadRepository, NotificationReadRepository>();
            services.AddScoped<ITelegramConfigurationRepository, TelegramConfigurationRepository>();
            services.AddScoped<
                ITelegramNotificationReadRepository,
                TelegramNotificationReadRepository
            >();
            services.AddScoped<ITelegramDeliveryRepository, TelegramDeliveryRepository>();
            services.AddScoped<IUnreadableSecretsRepository, UnreadableSecretsRepository>();
            services.AddScoped<IFirstStartSetupStatusRepository, FirstStartSetupStatusRepository>();
            services.AddScoped<
                IReleaseFolderAutomationReadRepository,
                ReleaseFolderAutomationRepository
            >();
            services.AddScoped<
                IReleaseFolderAutomationWriteRepository,
                ReleaseFolderAutomationRepository
            >();
            services.AddScoped<ILocalFolderScanRepository, ReleaseFolderAutomationRepository>();
            services.AddScoped<IReleaseFolderUsageRepository, ReleaseFolderUsageRepository>();
            services.AddScoped<IReleaseReadRepository, ReleaseReadRepository>();
            services.AddScoped<IQualityGateRepository, QualityGateRepository>();
            services.AddScoped<IQualityGateResetRepository, QualityGateResetRepository>();
            services.AddScoped<IReleaseForumPostUploadRepository>(serviceProvider =>
                (ReleaseReadRepository)serviceProvider.GetRequiredService<IReleaseReadRepository>()
            );
            services.AddScoped<IForumPostImageLinkRepository>(serviceProvider =>
                (ReleaseReadRepository)serviceProvider.GetRequiredService<IReleaseReadRepository>()
            );
            services.AddScoped<IReleaseCollectionReadRepository, ReleaseCollectionRepository>();
            services.AddScoped<IReleaseCollectionWriteRepository, ReleaseCollectionRepository>();
            services.AddScoped<
                IReleaseCollectionForumPostRepository,
                ReleaseCollectionForumPostRepository
            >();
            services.AddScoped<IArchiveConfigWriteRepository, ArchiveConfigWriteRepository>();
            services.AddScoped<IArchivePartSizeChangeRepository, ArchivePartSizeChangeRepository>();
            services.AddScoped<
                IReleasePostQueueRequeueRepository,
                ReleasePostQueueRequeueRepository
            >();
            services.AddScoped<
                IReleaseLinkCrypterAdditionRepository,
                ReleaseLinkCrypterAdditionRepository
            >();
            services.AddScoped<
                IReleaseImageHosterAdditionRepository,
                ReleaseImageHosterAdditionRepository
            >();
            services.AddScoped<
                IReleaseCollectionPostQueueRequeueRepository,
                ReleaseCollectionPostQueueRequeueRepository
            >();
            services.AddScoped<
                IReleaseCollectionLinkCrypterAdditionRepository,
                ReleaseCollectionLinkCrypterAdditionRepository
            >();
            services.AddScoped<
                IReleaseCollectionImageHosterAdditionRepository,
                ReleaseCollectionImageHosterAdditionRepository
            >();
            services.AddScoped<IArchiveReadRepository, ArchiveReadRepository>();
            services.AddScoped<
                IApplicationConfigurationOverrideReadRepository,
                ApplicationConfigurationOverrideRepository
            >();
            services.AddScoped<
                IApplicationConfigurationOverrideWriteRepository,
                ApplicationConfigurationOverrideRepository
            >();
            services.AddScoped<IUploadReadRepository, UploadReadRepository>();
            services.AddScoped<IUploadConfigReadRepository, UploadConfigReadRepository>();
            services.AddScoped<IUploadConfigWriteRepository, UploadConfigWriteRepository>();
            services.AddScoped<
                ILinkCrypterRegistrationWriteRepository,
                LinkCrypterRegistrationWriteRepository
            >();
            services.AddScoped<
                ILinkCrypterRegistrationReadRepository,
                LinkCrypterRegistrationReadRepository
            >();
            services.AddScoped<
                ILinkCrypterContainerCreationWriteRepository,
                LinkCrypterContainerCreationWriteRepository
            >();
            services.AddScoped<ILinkCrypterImportRepository, LinkCrypterImportRepository>();
            services.AddScoped<ILinkCrypterImportReadRepository, LinkCrypterImportReadRepository>();
            services.AddScoped<
                IUploadConfigLinkCrypterReadRepository,
                UploadConfigLinkCrypterReadRepository
            >();
            services.AddScoped<
                IUploadConfigLinkCrypterWriteRepository,
                UploadConfigLinkCrypterWriteRepository
            >();
            services.AddScoped<
                INfoDatabaseRegistrationReadRepository,
                NfoDatabaseRegistrationRepository
            >();
            services.AddScoped<
                INfoDatabaseRegistrationWriteRepository,
                NfoDatabaseRegistrationRepository
            >();
            services.AddScoped<
                IMediaDatabaseRegistrationReadRepository,
                MediaDatabaseRegistrationRepository
            >();
            services.AddScoped<
                IMediaDatabaseRegistrationWriteRepository,
                MediaDatabaseRegistrationRepository
            >();
            services.AddScoped<IReleaseCollectionInfoRepository, ReleaseCollectionInfoRepository>();
            services.AddScoped<IMediaMetadataResolverRepository, MediaMetadataResolverRepository>();
            services.AddScoped<
                IRemoteSourceRegistrationReadRepository,
                RemoteSourceRegistrationRepository
            >();
            services.AddScoped<
                IRemoteSourceRegistrationWriteRepository,
                RemoteSourceRegistrationRepository
            >();
            services.AddScoped<
                IRemoteSourceAutomationReadRepository,
                RemoteSourceAutomationRepository
            >();
            services.AddScoped<
                IRemoteSourceAutomationWriteRepository,
                RemoteSourceAutomationRepository
            >();
            services.AddScoped<IRemoteSourceScanRepository, RemoteSourceAutomationRepository>();
            services.AddScoped<IRemoteSourceDownloadRepository, RemoteSourceDownloadRepository>();
            services.AddScoped<IRemoteDownloadReleaseRepository, RemoteSourceDownloadRepository>();
            services.AddScoped<
                IRemoteDownloadRawFileCleanupRepository,
                RemoteSourceDownloadRepository
            >();
            services.AddScoped<
                IRemoteDownloadVerificationAndExtractionRepository,
                RemoteSourceDownloadRepository
            >();
            services.AddScoped<
                IRemoteSourceDownloadReadRepository,
                RemoteSourceDownloadReadRepository
            >();
        }
    }
}
