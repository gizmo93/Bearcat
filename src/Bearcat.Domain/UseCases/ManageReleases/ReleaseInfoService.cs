using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.ManageForumPostTemplates.Rendering;
using Bearcat.Domain.UseCases.ManageForumPostTemplates.Repositories;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.NfoGeneration;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.ManageReleases;

public class ReleaseInfoService(
    IReleaseInfoRepository repository,
    ReleaseClassificationService classificationService,
    ForumPostRenderService forumPostRenderService,
    IForumPostTemplateReadRepository forumPostTemplateReadRepository,
    ILogger<ReleaseInfoService> logger
)
{
    public async Task DeleteAsync(int releaseId, CancellationToken cancellationToken = default)
    {
        var release = await repository.GetReleaseWithInfoAsync(releaseId, cancellationToken);

        if (release.ReleaseInfo is not null)
        {
            repository.Remove(release.ReleaseInfo);
        }

        if (release.Metadata is not null)
        {
            repository.Remove(release.Metadata);
        }

        release.ReleaseInfoCheckedAt = null;
        release.MetadataCheckedAt = null;

        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateReleaseInfoAsync(
        int releaseId,
        EditReleaseInfoData data,
        CancellationToken cancellationToken = default
    )
    {
        var release = await repository.GetReleaseForMetadataUpdateAsync(
            releaseId,
            cancellationToken
        );

        var newCoverUrl = data.CoverUrl.TrimOrNullWhenWhitespace();
        var previousCoverUrl = release.Metadata?.CoverUrl;

        var releaseInfo = release.ReleaseInfo;
        if (releaseInfo is null)
        {
            releaseInfo = ReleaseInfo.CreatePlaceholder(ReleaseInfo.ManualSource, release.Name);
            release.ReleaseInfo = releaseInfo;
        }

        releaseInfo.ReleaseName = data.ReleaseName.TrimOrNullWhenWhitespace() ?? release.Name;
        releaseInfo.VideoType = data.VideoType.TrimOrNullWhenWhitespace();
        releaseInfo.AudioType = data.AudioType.TrimOrNullWhenWhitespace();
        releaseInfo.SizeNumber = data.SizeNumber;
        releaseInfo.SizeUnit = data.SizeUnit.TrimOrNullWhenWhitespace();
        releaseInfo.ReleaseDatabaseUrl = data.ReleaseDatabaseUrl.TrimOrNullWhenWhitespace();

        var metadata = release.Metadata;
        if (metadata is null)
        {
            metadata = new ReleaseMetadata
            {
                MetadataDatabaseClassName = ReleaseMetadata.ManualSource,
            };
            release.Metadata = metadata;
        }

        metadata.MetadataDatabaseClassName = ReleaseMetadata.ManualSource;
        metadata.Title = releaseInfo.ReleaseName;
        metadata.CoverUrl = newCoverUrl;
        metadata.Genre = data.Genre.TrimOrNullWhenWhitespace();
        metadata.Description = data.Description.TrimOrNullWhenWhitespace();

        RemoveCompletedImageUploadsWhenCoverUrlChanged(release, previousCoverUrl);

        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task GenerateNfoAsync(
        int releaseId,
        int? forumPostTemplateId,
        CancellationToken cancellationToken = default
    )
    {
        var templateBody = forumPostTemplateId is null
            ? DefaultNfoTemplate.Body
            : await GetNfoTemplateBodyAsync(forumPostTemplateId.Value, cancellationToken);

        var renderResult = await forumPostRenderService.RenderTemplateBodyAsync(
            type: ForumPostTemplateType.Nfo,
            entityId: releaseId,
            templateBody: templateBody,
            distributionSiteRegistrationId: null,
            cancellationToken: cancellationToken
        );

        if (renderResult.Errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"Rendering the NFO template failed: {string.Join("; ", renderResult.Errors)}"
            );
        }

        var release = await repository.GetReleaseWithInfoAsync(releaseId, cancellationToken);
        var fileName = ReleaseNfoService.GetSafeNfoFileName(release.Name, release.Name);

        if (release.ReleaseNfo is null)
        {
            release.ReleaseNfo = new ReleaseNfo
            {
                FileName = fileName,
                Content = renderResult.Content,
                IsGenerated = true,
            };
        }
        else
        {
            release.ReleaseNfo.FileName = fileName;
            release.ReleaseNfo.Content = renderResult.Content;
            release.ReleaseNfo.IsGenerated = true;
        }

        await repository.SaveChangesAsync(cancellationToken);
    }

    private async Task<string> GetNfoTemplateBodyAsync(
        int forumPostTemplateId,
        CancellationToken cancellationToken
    )
    {
        var template = await forumPostTemplateReadRepository.GetDetailAsync(
            forumPostTemplateId,
            cancellationToken
        )
            ?? throw new InvalidOperationException(
                $"Forum post template {forumPostTemplateId} does not exist."
            );

        if (template.Type != ForumPostTemplateType.Nfo)
        {
            throw new InvalidOperationException(
                $"Forum post template {forumPostTemplateId} is not an NFO template."
            );
        }

        return template.TemplateBody;
    }

    public async Task DeleteGeneratedNfoAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var release = await repository.GetReleaseWithInfoAsync(releaseId, cancellationToken);

        if (release.ReleaseNfo is not { IsGenerated: true })
        {
            throw new InvalidOperationException(
                $"Release {release.Name} has no generated NFO to delete"
            );
        }

        repository.Remove(release.ReleaseNfo);
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateNfoAsync(
        int releaseId,
        string? fileName,
        string content,
        CancellationToken cancellationToken = default
    )
    {
        var release = await repository.GetReleaseWithInfoAsync(releaseId, cancellationToken);

        var safeFileName = ReleaseNfoService.GetSafeNfoFileName(
            fileName ?? string.Empty,
            release.Name
        );

        if (release.ReleaseNfo is null)
        {
            release.ReleaseNfo = new ReleaseNfo { FileName = safeFileName, Content = content };
        }
        else
        {
            release.ReleaseNfo.FileName = safeFileName;
            release.ReleaseNfo.Content = content;
            release.ReleaseNfo.IsGenerated = false;
        }

        ReleaseExternalIdentifierService.SyncImdbIds(
            release: release,
            source: ExternalIdentifierSource.Nfo,
            values: [content]
        );
        ReleaseExternalIdentifierService.SyncSteamAppIds(
            release: release,
            source: ExternalIdentifierSource.Nfo,
            values: [content]
        );

        classificationService.Classify(release);

        release.MetadataCheckedAt = null;

        if (release.ReleaseCollection is not null)
        {
            release.ReleaseCollection.MetadataCheckedAt = null;
        }

        await repository.SaveChangesAsync(cancellationToken);

        if (release.ReleaseFolderPath is null)
        {
            return;
        }

        try
        {
            await ReleaseNfoService.SaveNfoFileAsync(
                releaseFolderPath: release.ReleaseFolderPath,
                fileName: safeFileName,
                releaseName: release.Name,
                content: content,
                overwrite: true,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            logger.LogWarning(
                exception,
                "Failed to write manually edited NFO file for release {ReleaseName}",
                release.Name
            );
        }
    }

    public void RemoveCompletedImageUploadsWhenCoverUrlChanged(
        Release release,
        string? previousCoverUrl
    )
    {
        if (string.Equals(previousCoverUrl, release.Metadata?.CoverUrl, StringComparison.Ordinal))
        {
            return;
        }

        var uploadedImages = release
            .ImageUploadConfigs.SelectMany(config => config.ImageUploads)
            .Where(upload =>
                upload.ReleaseScreenshotId == null && upload.UploadState == UploadState.Completed
            )
            .ToList();

        foreach (var uploadedImage in uploadedImages)
        {
            repository.Remove(uploadedImage);
        }
    }
}
