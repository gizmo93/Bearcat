using Bearcat.Abstractions.ImageHoster.Results;
using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseRead;

internal sealed class ReleaseReadRepositoryTestData(BearcatDbContext dbContext)
{
    public static readonly DateTime MidnightUtc = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    public Release AddRelease(
        string name,
        ReleaseContentType releaseContentType = ReleaseContentType.Movie,
        ReleaseType releaseType = ReleaseType.Managed,
        string? releaseFolderPath = null
    )
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = $"{name} group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
            Releases = [],
        };
        var release = new Release
        {
            Name = name,
            CreatedAt = MidnightUtc,
            ReleaseType = releaseType,
            ReleaseContentType = releaseContentType,
            ReleaseFolderPath =
                releaseType == ReleaseType.Managed
                    ? releaseFolderPath ?? $"/data/releases/{name}"
                    : null,
            ReleaseGroup = releaseGroup,
            ArchiveConfigs = [],
            UploadConfigs = [],
        };
        dbContext.Releases.Add(release);

        return release;
    }

    public ReleaseCollection AddReleaseCollection(string name)
    {
        var releaseCollection = new ReleaseCollection
        {
            Name = name,
            Key = name.ToLowerInvariant(),
            CreatedAt = MidnightUtc,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseGroup = new ReleaseGroup
            {
                Name = $"{name} group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
                Releases = [],
            },
        };
        dbContext.ReleaseCollections.Add(releaseCollection);

        return releaseCollection;
    }

    public HosterRegistration AddHosterRegistration(string name)
    {
        var hosterRegistration = new HosterRegistration
        {
            Name = name,
            SerializedConfig = "{}",
            HosterClassName = "ExampleHoster",
            IsActive = true,
            UploadConfigs = [],
        };
        dbContext.HosterRegistrations.Add(hosterRegistration);

        return hosterRegistration;
    }

    public ArchiveConfig AddArchiveConfig(
        Release release,
        string name,
        string archiverName = "RarArchiver",
        string? archivePassword = null
    )
    {
        var archiveConfig = new ArchiveConfig
        {
            Release = release,
            Name = name,
            ArchiveFilesBasePath = "/data/archives",
            ArchiverName = archiverName,
            ArchivePassword = archivePassword,
            ArchiveFileSizeMb = 100,
            Archives = [],
            UploadConfigs = [],
        };
        dbContext.ArchiveConfigs.Add(archiveConfig);

        return archiveConfig;
    }

    public UploadConfig AddUploadConfig(
        Release release,
        string name,
        HosterRegistration? hosterRegistration = null,
        ArchiveConfig? archiveConfig = null
    )
    {
        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            Name = name,
            HosterRegistration = hosterRegistration ?? AddHosterRegistration($"{name} hoster"),
            ArchiveConfig = archiveConfig ?? AddArchiveConfig(release, $"{name} archive"),
            LinkCrypters = [],
            Uploads = [],
        };
        dbContext.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    public UploadConfig AddVideoUploadConfig(
        Release release,
        string name,
        HosterRegistration? hosterRegistration = null
    )
    {
        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.VideoFiles,
            Release = release,
            Name = name,
            HosterRegistration = hosterRegistration ?? AddHosterRegistration($"{name} hoster"),
            LinkCrypters = [],
            Uploads = [],
        };
        dbContext.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    public Upload AddUpload(
        UploadConfig uploadConfig,
        DateTime createdAt,
        DateTime? uploadedAt,
        UploadState uploadState = UploadState.Completed,
        OnlineState onlineState = OnlineState.Online
    )
    {
        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = uploadConfig.HosterRegistration,
            CreatedAt = createdAt,
            UploadedAt = uploadedAt,
            UploadState = uploadState,
            OnlineState = onlineState,
            UploadedFiles = [],
            LinkCrypterContainers = [],
            Notifications = [],
        };
        dbContext.Uploads.Add(upload);

        return upload;
    }

    public UploadedFile AddUploadedFile(
        Upload upload,
        string fullFileName,
        string hosterFileLink,
        OnlineState onlineState = OnlineState.Online
    )
    {
        upload.Archive ??= AddArchive(upload.UploadConfig.ArchiveConfig!, upload.CreatedAt);

        var archiveFile = new ArchiveFile
        {
            Archive = upload.Archive,
            FullFileName = fullFileName,
            UploadedFiles = [],
        };
        var uploadedFile = new UploadedFile
        {
            Upload = upload,
            ArchiveFile = archiveFile,
            HosterFileLink = hosterFileLink,
            OnlineState = onlineState,
            CreatedAt = upload.CreatedAt,
        };
        dbContext.AddRange(archiveFile, uploadedFile);

        return uploadedFile;
    }

    public UploadedFile AddVideoUploadedFile(
        Upload upload,
        string videoFileRelativePath,
        string hosterFileLink,
        string? hosterEmbedLink = null
    )
    {
        var uploadedFile = new UploadedFile
        {
            Upload = upload,
            VideoFileRelativePath = videoFileRelativePath,
            HosterFileLink = hosterFileLink,
            HosterEmbedLink = hosterEmbedLink,
            OnlineState = OnlineState.Online,
            CreatedAt = upload.CreatedAt,
        };
        dbContext.UploadedFiles.Add(uploadedFile);

        return uploadedFile;
    }

    public Archive AddArchive(
        ArchiveConfig archiveConfig,
        DateTime createdAt,
        ArchiveState archiveState = ArchiveState.Created
    )
    {
        var archive = new Archive
        {
            ArchiveConfig = archiveConfig,
            ArchiveFolderPath = "/data/archives",
            CreatedAt = createdAt,
            ArchiveState = archiveState,
            ArchiveFileSizeMb = 100,
            ArchiveFiles = [],
            Uploads = [],
            Notifications = [],
        };
        dbContext.Archives.Add(archive);

        return archive;
    }

    public LinkCrypterRegistration AddLinkCrypterRegistration(
        string name,
        string linkCrypterClassName = "FileCrypt"
    )
    {
        var linkCrypterRegistration = new LinkCrypterRegistration
        {
            Name = name,
            LinkCrypterClassName = linkCrypterClassName,
            SerializedConfig = "{}",
            IsActive = true,
        };
        dbContext.LinkCrypterRegistrations.Add(linkCrypterRegistration);

        return linkCrypterRegistration;
    }

    public UploadConfigLinkCrypter AddUploadConfigLinkCrypter(
        UploadConfig uploadConfig,
        LinkCrypterRegistration linkCrypterRegistration,
        LinkCrypterContainerScope containerScope = LinkCrypterContainerScope.Release,
        string? password = null
    )
    {
        var uploadConfigLinkCrypter = new UploadConfigLinkCrypter
        {
            UploadConfig = uploadConfig,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerScope = containerScope,
            Password = password,
            LinkCrypterContainers = [],
        };
        dbContext.UploadConfigLinkCrypters.Add(uploadConfigLinkCrypter);

        return uploadConfigLinkCrypter;
    }

    public LinkCrypterContainer AddReleaseContainer(
        Upload upload,
        LinkCrypterRegistration linkCrypterRegistration,
        string containerUrl,
        DateTime createdAt,
        UploadConfigLinkCrypter? uploadConfigLinkCrypter = null
    )
    {
        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.Release,
            Upload = upload,
            UploadConfigLinkCrypter = uploadConfigLinkCrypter,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerUrl = containerUrl,
            State = LinkCrypterContainerState.Created,
            CreatedAt = createdAt,
            Notifications = [],
        };
        dbContext.LinkCrypterContainers.Add(container);

        return container;
    }

    public LinkCrypterContainer AddCollectionContainer(
        IReadOnlyList<Upload> sourceUploads,
        LinkCrypterRegistration linkCrypterRegistration,
        string containerUrl,
        DateTime createdAt
    )
    {
        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.ReleaseCollection,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerUrl = containerUrl,
            State = LinkCrypterContainerState.Created,
            CreatedAt = createdAt,
            SourceUploads = sourceUploads
                .Select(upload => new LinkCrypterContainerSourceUpload { Upload = upload })
                .ToList(),
            Notifications = [],
        };
        dbContext.LinkCrypterContainers.Add(container);

        return container;
    }

    public LinkCrypterContainer AddAllHostersContainer(
        Release release,
        IReadOnlyList<Upload> sourceUploads,
        LinkCrypterRegistration linkCrypterRegistration,
        string containerUrl,
        DateTime createdAt
    )
    {
        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.ReleaseAllHosters,
            Release = release,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerUrl = containerUrl,
            State = LinkCrypterContainerState.Created,
            CreatedAt = createdAt,
            SourceUploads = sourceUploads
                .Select(upload => new LinkCrypterContainerSourceUpload { Upload = upload })
                .ToList(),
            Notifications = [],
        };
        dbContext.LinkCrypterContainers.Add(container);

        return container;
    }

    public ImageUploadConfig AddImageUploadConfig(
        string name,
        Release? release = null,
        ReleaseCollection? releaseCollection = null
    )
    {
        var imageUploadConfig = new ImageUploadConfig
        {
            Release = release,
            ReleaseCollection = releaseCollection,
            Name = name,
            ImageHosterRegistration = new ImageHosterRegistration
            {
                Name = $"{name} image hoster",
                ImageHosterClassName = "PiXhost",
                SerializedConfig = "{}",
                IsActive = true,
            },
        };
        dbContext.ImageUploadConfigs.Add(imageUploadConfig);

        return imageUploadConfig;
    }

    public ImageUpload AddImageUpload(
        ImageUploadConfig imageUploadConfig,
        DateTime createdAt,
        DateTime? uploadedAt,
        IReadOnlyList<ImageUploadUrl> imageUrls,
        UploadState uploadState = UploadState.Completed,
        ReleaseScreenshot? releaseScreenshot = null
    )
    {
        var imageUpload = new ImageUpload
        {
            ImageUploadConfig = imageUploadConfig,
            ReleaseScreenshot = releaseScreenshot,
            CreatedAt = createdAt,
            UploadedAt = uploadedAt,
            UploadState = uploadState,
            ImageUrls = imageUrls.ToList(),
        };
        dbContext.ImageUploads.Add(imageUpload);

        return imageUpload;
    }

    public ReleaseScreenshot AddReleaseScreenshot(
        Release release,
        ReleaseScreenshotKind kind,
        int index,
        TimeSpan? timestamp
    )
    {
        var releaseScreenshot = new ReleaseScreenshot
        {
            Release = release,
            Kind = kind,
            Index = index,
            Timestamp = timestamp,
            RelativeFilePath = $"screenshots/{kind}-{index}.jpg",
            Width = 1920,
            Height = 1080,
            SizeBytes = 1024,
            CreatedAt = MidnightUtc,
        };
        dbContext.ReleaseScreenshots.Add(releaseScreenshot);

        return releaseScreenshot;
    }

    public void AddOnlineStateReleases()
    {
        AddRelease("Bearcat.NoUploadConfigs.2026-GRP");

        var allOnlineRelease = AddRelease("Bearcat.AllOnline.2026-GRP");
        var allOnlineFirstConfig = AddUploadConfig(allOnlineRelease, "All online 1");
        AddUpload(allOnlineFirstConfig, MidnightUtc, MidnightUtc, onlineState: OnlineState.Offline);
        AddUpload(allOnlineFirstConfig, MidnightUtc.AddHours(1), MidnightUtc.AddHours(1));
        AddUpload(AddUploadConfig(allOnlineRelease, "All online 2"), MidnightUtc, MidnightUtc);

        var partiallyOnlineRelease = AddRelease("Bearcat.PartiallyOnline.2026-GRP");
        var partiallyOnlineFirstConfig = AddUploadConfig(
            partiallyOnlineRelease,
            "Partially online 1"
        );
        AddUpload(partiallyOnlineFirstConfig, MidnightUtc, MidnightUtc);
        AddUpload(
            partiallyOnlineFirstConfig,
            MidnightUtc.AddMilliseconds(500),
            MidnightUtc.AddMilliseconds(500)
        );
        AddUpload(
            AddUploadConfig(partiallyOnlineRelease, "Partially online 2"),
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );
        AddUploadConfig(partiallyOnlineRelease, "Partially online 3");

        var offlineRelease = AddRelease("Bearcat.Offline.2026-GRP");
        AddUpload(
            AddUploadConfig(offlineRelease, "Offline 1"),
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );
        AddUpload(
            AddUploadConfig(offlineRelease, "Offline 2"),
            MidnightUtc,
            null,
            UploadState.Failed,
            OnlineState.Unknown
        );
    }

    public void AddSortOrderReleases()
    {
        var firstRelease = AddRelease("Bearcat.A.2026-GRP");
        firstRelease.CreatedAt = MidnightUtc.AddDays(1);
        var firstUpload = AddUpload(
            AddUploadConfig(firstRelease, "A offline"),
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(firstUpload, "A.part1.rar", "https://hoster.test/a1").DownloadCount = 3;

        var secondRelease = AddRelease("Bearcat.B.2026-GRP");
        secondRelease.CreatedAt = MidnightUtc.AddDays(3);
        secondRelease.UploadsPostedAt = MidnightUtc.AddDays(5);

        var thirdRelease = AddRelease("Bearcat.C.2026-GRP");
        thirdRelease.CreatedAt = MidnightUtc.AddDays(2);
        thirdRelease.UploadsPostedAt = MidnightUtc.AddDays(6);
        AddUploadConfig(thirdRelease, "C without upload");
        var thirdUpload = AddUpload(
            AddUploadConfig(thirdRelease, "C offline"),
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(thirdUpload, "C.part1.rar", "https://hoster.test/c1").DownloadCount = 10;
        AddUploadedFile(thirdUpload, "C.part2.rar", "https://hoster.test/c2").DownloadCount = 4;

        var fourthRelease = AddRelease("Bearcat.D.2026-GRP");
        fourthRelease.UploadsPostedAt = MidnightUtc.AddDays(4);
        var fourthUpload = AddUpload(
            AddUploadConfig(fourthRelease, "D online"),
            MidnightUtc,
            MidnightUtc
        );
        AddUploadedFile(fourthUpload, "D.part1.rar", "https://hoster.test/d1").DownloadCount = 10;
    }

    public static ImageUploadUrl CreateImageUrl(ImageSize imageSize, string url)
    {
        return new ImageUploadUrl { ImageSize = imageSize, Url = url };
    }
}
