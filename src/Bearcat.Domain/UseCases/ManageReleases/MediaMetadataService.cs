using Bearcat.Abstractions;
using Bearcat.Abstractions.Media;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleases.Parsers;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UseCases.ManageReleases;

public class MediaMetadataService(
    IMediaMetadataRepository repository,
    IMediaMetadataExtractor extractor,
    IFileSystemService fileSystemService,
    ReleaseClassificationService classificationService,
    TimeProvider timeProvider,
    ILogger<MediaMetadataService> logger
)
{
    public async Task TryExtractAsync(
        Release release,
        CancellationToken cancellationToken = default
    )
    {
        if (release.ReleaseType != ReleaseType.Managed)
        {
            return;
        }

        await ExtractIntoReleaseAsync(release, cancellationToken);
    }

    public async Task ExtractForReleaseAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var release = await repository.GetReleaseWithMediaFilesAsync(releaseId, cancellationToken);

        if (release?.ReleaseType is not ReleaseType.Managed)
        {
            return;
        }

        foreach (var existingMediaFile in release.MediaFiles.ToList())
        {
            repository.RemoveMediaFile(existingMediaFile);
        }

        foreach (var existingExternalSubtitle in release.ExternalSubtitles.ToList())
        {
            repository.RemoveExternalSubtitle(existingExternalSubtitle);
        }

        await ExtractIntoReleaseAsync(release, cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);
    }

    private async Task ExtractIntoReleaseAsync(Release release, CancellationToken cancellationToken)
    {
        var releaseFolderPath = release.ReleaseFolderPath;

        if (string.IsNullOrWhiteSpace(releaseFolderPath) || !Directory.Exists(releaseFolderPath))
        {
            release.MediaFiles = [];
            release.ExternalSubtitles = [];
        }
        else
        {
            var filePaths = GetFilePathsInReleaseFolder(releaseFolderPath);

            release.MediaFiles = await BuildMediaFilesAsync(
                releaseFolderPath: releaseFolderPath,
                filePaths: filePaths,
                cancellationToken: cancellationToken
            );

            release.ExternalSubtitles = await BuildExternalSubtitlesAsync(
                releaseFolderPath: releaseFolderPath,
                filePaths: filePaths,
                cancellationToken: cancellationToken
            );
        }

        release.MediaMetadataExtractedAt = timeProvider.GetLocalNow();

        classificationService.Classify(release);
    }

    private List<string> GetFilePathsInReleaseFolder(string releaseFolderPath)
    {
        try
        {
            return fileSystemService
                .GetFilesInPath(releaseFolderPath, recursive: true)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                exception,
                "Failed to enumerate media files in {ReleaseFolderPath}",
                releaseFolderPath
            );
            return [];
        }
    }

    private async Task<List<ReleaseMediaFile>> BuildMediaFilesAsync(
        string releaseFolderPath,
        List<string> filePaths,
        CancellationToken cancellationToken
    )
    {
        var mediaFiles = new List<ReleaseMediaFile>();

        var probedFilePaths = filePaths.Where(filePath =>
            MediaFileTypes.IsVideoFile(filePath) || MediaFileTypes.IsDiscImageFile(filePath)
        );

        foreach (var filePath in probedFilePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var probe = await extractor.ExtractAsync(filePath, cancellationToken);

            if (probe is null)
            {
                continue;
            }

            var metadata = MediaInfoOutputParser.Parse(probe.Json);

            if (metadata is null)
            {
                logger.LogWarning("mediainfo could not read media file {FilePath}", filePath);
                continue;
            }

            mediaFiles.Add(
                new ReleaseMediaFile
                {
                    RelativePath = Path.GetRelativePath(releaseFolderPath, filePath),
                    SizeBytes = MediaFileTypes.IsDiscImageFile(filePath)
                        ? fileSystemService.GetFileSizeBytes(filePath)
                        : metadata.SizeBytes ?? 0,
                    MediaInfoJson = probe.Json,
                    MediaInfoText = probe.Text,
                }
            );
        }

        return mediaFiles;
    }

    private async Task<List<ReleaseExternalSubtitle>> BuildExternalSubtitlesAsync(
        string releaseFolderPath,
        List<string> filePaths,
        CancellationToken cancellationToken
    )
    {
        var externalSubtitles = new List<ReleaseExternalSubtitle>();

        foreach (var filePath in filePaths.Where(MediaFileTypes.IsExternalSubtitleFile))
        {
            List<string?> languages;

            try
            {
                languages = await ReadExternalSubtitleLanguagesAsync(filePath, cancellationToken);
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(
                    exception,
                    "Failed to read external subtitle file {FilePath}",
                    filePath
                );
                continue;
            }

            var relativePath = Path.GetRelativePath(releaseFolderPath, filePath);

            externalSubtitles.AddRange(
                languages.Select(language => new ReleaseExternalSubtitle
                {
                    RelativePath = relativePath,
                    Language = language,
                })
            );
        }

        return externalSubtitles;
    }

    private static async Task<List<string?>> ReadExternalSubtitleLanguagesAsync(
        string filePath,
        CancellationToken cancellationToken
    )
    {
        if (!MediaFileTypes.IsVobSubIndexFile(filePath))
        {
            return [ExternalSubtitleLanguageParser.ParseFileNameLanguage(filePath)];
        }

        var lines = await File.ReadAllLinesAsync(filePath, cancellationToken);

        return ExternalSubtitleLanguageParser.ParseVobSubIndexLanguages(lines);
    }
}
