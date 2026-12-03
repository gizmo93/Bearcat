using Bearcat.Abstractions;
using Bearcat.Abstractions.Configurations;
using Bearcat.Domain.Configurations;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageArchives.FailedArchiveCreations;
using Bearcat.Domain.UseCases.ManageArchives.InterruptedArchives;
using Bearcat.Domain.UseCases.ManageArchives.LocalArchiveSizeLimit;
using Bearcat.Domain.UseCases.ManageArchives.NewArchivePacking;
using Bearcat.Domain.UseCases.ManageArchives.Repositories;
using Bearcat.Domain.UseCases.ManageArchives.Reuploads;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.ManageArchives;

public class ArchiveCreationService(
    IArchiveCreationRepository repository,
    ILogger<ArchiveCreationService> logger,
    IFileSystemService fileSystemService,
    IApplicationConfigurationProvider configurationProvider,
    IServiceScopeFactory serviceScopeFactory,
    InterruptedArchiveRecoveryService interruptedArchiveRecoveryService,
    FailedArchiveCreationService failedArchiveCreationService,
    ExistingArchiveAssignmentService existingArchiveAssignmentService,
    LocalArchiveSizeLimitService localArchiveSizeLimitService
)
{
    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await interruptedArchiveRecoveryService.RecoverOrDeleteInterruptedArchivesAsync(
            cancellationToken
        );
        await failedArchiveCreationService.FailUploadsWaitingForCreationFailedArchivesAsync(
            cancellationToken
        );
        await AssignExistingOrCreateNewArchivesForUploadsWithoutArchiveAsync(cancellationToken);
    }

    private async Task AssignExistingOrCreateNewArchivesForUploadsWithoutArchiveAsync(
        CancellationToken cancellationToken
    )
    {
        var uploadsWithoutArchive = await repository.GetUploadsWithoutArchiveAsync(
            cancellationToken
        );

        var archivesToCreate = new List<(ArchiveConfig ArchiveConfig, List<Upload> Uploads)>();

        foreach (
            var uploadsOfArchiveConfig in uploadsWithoutArchive.GroupBy(upload =>
                upload.UploadConfig.ArchiveConfig!
            )
        )
        {
            var archiveConfig = uploadsOfArchiveConfig.Key;
            var uploads = uploadsOfArchiveConfig.ToList();

            logger.LogInformation(
                "Processing uploads {UploadIds} for UploadConfig {UploadConfigIds} without archive",
                uploads.Select(u => u.Id),
                uploads.Select(u => u.UploadConfigId)
            );

            var existingArchiveAssignmentResult =
                await existingArchiveAssignmentService.AssignExistingArchiveAsync(
                    archiveConfig: archiveConfig,
                    uploads: uploads,
                    cancellationToken: cancellationToken
                );

            if (
                existingArchiveAssignmentResult
                is not ExistingArchiveAssignmentResult.NewArchiveRequired
            )
            {
                continue;
            }

            if (NewArchivesCanBeCreatedForRelease(uploads.First().UploadConfig.Release))
            {
                archivesToCreate.Add((archiveConfig, uploads));
            }
        }

        if (archivesToCreate.Count == 0)
        {
            return;
        }

        logger.LogInformation(
            "Creating {ArchiveCount} new archives for uploads",
            archivesToCreate.Count
        );

        await localArchiveSizeLimitService.DeleteOldestArchivesToFitAsync(
            requiredBytes: GetTotalSizeOfExistingReleaseFoldersBytes(archivesToCreate),
            cancellationToken: cancellationToken
        );

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(
                1,
                configurationProvider.GetValue<ArchiveCreationConfiguration>(c =>
                    c.MaxParallelArchiveCreations
                )
            ),
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            archivesToCreate.GroupBy(archiveToCreate => archiveToCreate.ArchiveConfig.Release.Id),
            parallelOptions,
            async (archivesToCreateOfRelease, releaseCancellationToken) =>
            {
                foreach (var (_, uploads) in archivesToCreateOfRelease)
                {
                    await using var scope = serviceScopeFactory.CreateAsyncScope();

                    await scope
                        .ServiceProvider.GetRequiredService<NewArchivePackingService>()
                        .CreateAndPackNewArchiveAsync(
                            uploadIds: uploads.Select(upload => upload.Id).ToList(),
                            cancellationToken: releaseCancellationToken
                        );
                }
            }
        );
    }

    private long GetTotalSizeOfExistingReleaseFoldersBytes(
        IReadOnlyList<(ArchiveConfig ArchiveConfig, List<Upload> Uploads)> archivesToCreate
    )
    {
        return archivesToCreate
            .Select(archiveToCreate => archiveToCreate.ArchiveConfig.Release.ReleaseFolderPath)
            .Where(releaseFolderPath =>
                !string.IsNullOrEmpty(releaseFolderPath)
                && fileSystemService.DirectoryExists(releaseFolderPath)
            )
            .Sum(releaseFolderPath =>
                fileSystemService.GetFolderFileCountAndSize(releaseFolderPath!).TotalBytes
            );
    }

    private static bool NewArchivesCanBeCreatedForRelease(Release release) =>
        release.ReleaseType is ReleaseType.Managed;
}
