using Bearcat.Abstractions.Archiver;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Moq;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseRead;

public class ReleaseReadRepositorySearchTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime MidnightUtc = ReleaseReadRepositoryTestData.MidnightUtc;

    private ReleaseReadRepositoryTestData testData = null!;
    private ReleaseReadRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        testData = new ReleaseReadRepositoryTestData(DbContext);
        repository = new ReleaseReadRepository(
            ReadDbContext,
            Mock.Of<IArchiverFactory>(),
            Mock.Of<ILinkCrypterFactory>(),
            Mock.Of<IHosterFactory>()
        );
    }

    [Test]
    public async Task SearchReleasesAsync_SearchTermWithDifferentCaseNonAsciiCharacters_ReturnsReleaseWithMatchingName()
    {
        // Arrange
        var matchingRelease = testData.AddRelease("Éclair.In.Paris.2026-GRP");
        testData.AddRelease("Bearcat.Other.2026-GRP");
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(SearchTerm: " éCL "),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
        result.Items.Single().Name.ShouldBe("Éclair.In.Paris.2026-GRP");
    }

    [Test]
    public async Task SearchReleasesAsync_SearchTermWithNonAsciiCharacters_MatchesNameOrReleaseFolderPath()
    {
        // Arrange
        var matchingRelease = testData.AddRelease(
            "Bearcat.Folder.2026-GRP",
            releaseFolderPath: "/data/Émigré/Bearcat.Folder.2026-GRP"
        );
        testData.AddRelease("Bearcat.Other.2026-GRP");
        testData.AddRelease("Émigré.Unmanaged.2026-GRP", releaseType: ReleaseType.Unmanaged);
        testData.AddRelease("Bearcat.Unmanaged.2026-GRP", releaseType: ReleaseType.Unmanaged);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(SearchTerm: "éMIGRÉ"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(2);
        result
            .Items.Select(item => item.Name)
            .ShouldBe(["Bearcat.Folder.2026-GRP", "Émigré.Unmanaged.2026-GRP"], ignoreOrder: true);
        result
            .Items.Single(item => item.ReleaseId == matchingRelease.Id)
            .ReleaseFolderPath.ShouldBe("/data/Émigré/Bearcat.Folder.2026-GRP");
    }

    [Test]
    public async Task SearchReleasesAsync_ConfigWithSeveralOnlineUploads_CountsOnlineUploadConfigOnce()
    {
        // Arrange
        testData.AddOnlineStateReleases();
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(4);
        var countsByName = result.Items.ToDictionary(
            item => item.Name,
            item => (item.UploadConfigsCount, item.OnlineUploadConfigsCount)
        );
        countsByName["Bearcat.AllOnline.2026-GRP"].ShouldBe((2, 2));
        countsByName["Bearcat.NoUploadConfigs.2026-GRP"].ShouldBe((0, 0));
        countsByName["Bearcat.Offline.2026-GRP"].ShouldBe((2, 0));
        countsByName["Bearcat.PartiallyOnline.2026-GRP"].ShouldBe((3, 1));
    }

    [Test]
    public async Task SearchReleasesAsync_HosterRegistrationFilter_ReturnsReleaseUsingThatHoster()
    {
        // Arrange
        var searchedHoster = testData.AddHosterRegistration("Searched hoster");
        var otherHoster = testData.AddHosterRegistration("Other hoster");
        var matchingRelease = testData.AddRelease("Bearcat.Searched.2026-GRP");
        testData.AddUploadConfig(matchingRelease, "Searched upload", searchedHoster);
        testData.AddUploadConfig(matchingRelease, "Other upload", otherHoster);
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        testData.AddUploadConfig(otherRelease, "Other upload", otherHoster);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(HosterRegistrationId: searchedHoster.Id),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_ArchiverNameFilter_ReturnsReleaseUsingThatArchiver()
    {
        // Arrange
        var matchingRelease = testData.AddRelease("Bearcat.SevenZip.2026-GRP");
        testData.AddArchiveConfig(matchingRelease, "RAR", "RarArchiver");
        testData.AddArchiveConfig(matchingRelease, "7z", "SevenZipArchiver");
        var otherRelease = testData.AddRelease("Bearcat.Rar.2026-GRP");
        testData.AddArchiveConfig(otherRelease, "RAR", "RarArchiver");
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(ArchiverName: " SevenZipArchiver "),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_LinkCrypterRegistrationFilter_ReturnsReleaseUsingThatLinkCrypter()
    {
        // Arrange
        var searchedLinkCrypter = testData.AddLinkCrypterRegistration("Searched crypter");
        var otherLinkCrypter = testData.AddLinkCrypterRegistration("Other crypter");
        var matchingRelease = testData.AddRelease("Bearcat.Searched.2026-GRP");
        var matchingUploadConfig = testData.AddUploadConfig(matchingRelease, "Searched upload");
        testData.AddUploadConfigLinkCrypter(matchingUploadConfig, otherLinkCrypter);
        testData.AddUploadConfigLinkCrypter(matchingUploadConfig, searchedLinkCrypter);
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        var otherUploadConfig = testData.AddUploadConfig(otherRelease, "Other upload");
        testData.AddUploadConfigLinkCrypter(otherUploadConfig, otherLinkCrypter);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(LinkCrypterRegistrationId: searchedLinkCrypter.Id),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_ImageUploadFailedFilter_ReturnsReleaseWithFailedImageUpload()
    {
        // Arrange
        var failedRelease = testData.AddRelease("Bearcat.ImageFailed.2026-GRP");
        testData.AddImageUpload(
            imageUploadConfig: testData.AddImageUploadConfig(
                "Failed cover",
                release: failedRelease
            ),
            createdAt: MidnightUtc,
            uploadedAt: null,
            imageUrls: [],
            uploadState: UploadState.Failed
        );
        var completedRelease = testData.AddRelease("Bearcat.ImageCompleted.2026-GRP");
        testData.AddImageUpload(
            imageUploadConfig: testData.AddImageUploadConfig(
                "Completed cover",
                release: completedRelease
            ),
            createdAt: MidnightUtc,
            uploadedAt: MidnightUtc,
            imageUrls: []
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(FailureKind: ReleaseFailureKind.ImageUploadFailed),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(failedRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_LinkCrypterContainerFailedFilter_ReturnsReleasesWithFailedReleaseOrAllHostersContainer()
    {
        // Arrange
        var linkCrypter = testData.AddLinkCrypterRegistration("Crypter");

        var releaseScopeRelease = testData.AddRelease("Bearcat.ReleaseScopeFailed.2026-GRP");
        var releaseScopeUpload = testData.AddUpload(
            uploadConfig: testData.AddUploadConfig(releaseScopeRelease, "Upload"),
            createdAt: MidnightUtc,
            uploadedAt: MidnightUtc
        );
        testData
            .AddReleaseContainer(
                upload: releaseScopeUpload,
                linkCrypterRegistration: linkCrypter,
                containerUrl: string.Empty,
                createdAt: MidnightUtc
            )
            .State = LinkCrypterContainerState.CreationFailed;

        var allHostersRelease = testData.AddRelease("Bearcat.AllHostersFailed.2026-GRP");
        var allHostersUpload = testData.AddUpload(
            uploadConfig: testData.AddUploadConfig(allHostersRelease, "Upload"),
            createdAt: MidnightUtc,
            uploadedAt: MidnightUtc
        );
        testData
            .AddAllHostersContainer(
                release: allHostersRelease,
                sourceUploads: [allHostersUpload],
                linkCrypterRegistration: linkCrypter,
                containerUrl: "https://crypter.example/all",
                createdAt: MidnightUtc
            )
            .State = LinkCrypterContainerState.UpdateFailed;

        var createdRelease = testData.AddRelease("Bearcat.Created.2026-GRP");
        var createdUpload = testData.AddUpload(
            uploadConfig: testData.AddUploadConfig(createdRelease, "Upload"),
            createdAt: MidnightUtc,
            uploadedAt: MidnightUtc
        );
        testData.AddReleaseContainer(
            upload: createdUpload,
            linkCrypterRegistration: linkCrypter,
            containerUrl: "https://crypter.example/release",
            createdAt: MidnightUtc
        );
        testData.AddAllHostersContainer(
            release: createdRelease,
            sourceUploads: [createdUpload],
            linkCrypterRegistration: linkCrypter,
            containerUrl: "https://crypter.example/created",
            createdAt: MidnightUtc
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(FailureKind: ReleaseFailureKind.LinkCrypterContainerFailed),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(2);
        result
            .Items.Select(item => item.ReleaseId)
            .ShouldBe([releaseScopeRelease.Id, allHostersRelease.Id], ignoreOrder: true);
    }

    [Test]
    public async Task SearchReleasesAsync_PostedLocationUrlWithDifferentCaseNonAsciiCharacters_ReturnsReleasePostedThere()
    {
        // Arrange
        var matchingRelease = testData.AddRelease("Bearcat.Posted.2026-GRP");
        matchingRelease.PostedLocations.Add(
            new PostedLocation
            {
                Url = "https://forum.example/threads/Café-near-Bearcat.123/",
                CreatedAt = MidnightUtc,
            }
        );
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        otherRelease.PostedLocations.Add(
            new PostedLocation
            {
                Url = "https://forum.example/threads/other.456/",
                CreatedAt = MidnightUtc,
            }
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(PostedLocationUrl: "CAFÉ-NEAR"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_ArchiveFileNameWithDifferentCaseNonAsciiCharacters_ReturnsReleaseWithThatFile()
    {
        // Arrange
        var matchingRelease = testData.AddRelease("Bearcat.Archive.2026-GRP");
        var matchingUpload = testData.AddUpload(
            testData.AddUploadConfig(matchingRelease, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddUploadedFile(
            matchingUpload,
            "Bearcat.Étude.2026-GRP.part01.rar",
            "https://hoster.example/files/abc"
        );
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        var otherUpload = testData.AddUpload(
            testData.AddUploadConfig(otherRelease, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddUploadedFile(
            otherUpload,
            "Bearcat.Other.2026-GRP.part01.rar",
            "https://hoster.example/files/def"
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(ArchiveFileName: "éTUDE"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Single().ReleaseId.ShouldBe(matchingRelease.Id);
    }

    [Test]
    public async Task SearchReleasesAsync_NonNumericUploadId_ReturnsNoReleases()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Upload.2026-GRP");
        testData.AddUpload(testData.AddUploadConfig(release, "Upload"), MidnightUtc, MidnightUtc);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(UploadId: "#abc"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(0);
        result.Items.ShouldBeEmpty();
    }

    [Test]
    public async Task SearchReleasesAsync_SecondPage_ReturnsRemainingReleasesOrderedByName()
    {
        // Arrange
        foreach (var number in new[] { 4, 7, 1, 6, 3, 2, 5 })
        {
            testData.AddRelease($"Bearcat.Page.0{number}.2026-GRP");
        }

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(PageIndex: 1, PageSize: 5),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(7);
        result.PageIndex.ShouldBe(1);
        result.PageSize.ShouldBe(5);
        result
            .Items.Select(item => item.Name)
            .ShouldBe(["Bearcat.Page.06.2026-GRP", "Bearcat.Page.07.2026-GRP"]);
    }

    [TestCase(ReleaseSearchSortOrder.NameAscending, new[] { "A", "B", "C", "D" })]
    [TestCase(ReleaseSearchSortOrder.CreatedAtDescending, new[] { "B", "C", "A", "D" })]
    [TestCase(ReleaseSearchSortOrder.UploadsPostedAtDescending, new[] { "C", "B", "D", "A" })]
    [TestCase(
        ReleaseSearchSortOrder.OfflineUploadConfigCountDescending,
        new[] { "C", "A", "B", "D" }
    )]
    [TestCase(ReleaseSearchSortOrder.DownloadCountDescending, new[] { "C", "D", "A", "B" })]
    public async Task SearchReleasesAsync_SortOrder_ReturnsReleasesInThatOrder(
        ReleaseSearchSortOrder sortOrder,
        string[] expectedReleaseNameParts
    )
    {
        // Arrange
        testData.AddSortOrderReleases();
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchReleasesAsync(
            new ReleaseSearchQuery(SortOrder: sortOrder),
            CancellationToken.None
        );

        // Assert
        result
            .Items.Select(item => item.Name)
            .ShouldBe(expectedReleaseNameParts.Select(part => $"Bearcat.{part}.2026-GRP"));
    }

    [Test]
    public async Task GetReleaseIdsOfSearchAsync_MoreMatchesThanPageSize_ReturnsIdsOfAllMatchingReleases()
    {
        // Arrange
        var matchingReleases = Enumerable
            .Range(1, 7)
            .Select(index => testData.AddRelease($"Bearcat.Match.{index}-GRP"))
            .ToList();

        testData.AddRelease("Bearcat.Other.2026-GRP");
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetReleaseIdsOfSearchAsync(
            new ReleaseSearchQuery(SearchTerm: "match", PageIndex: 1, PageSize: 5),
            CancellationToken.None
        );

        // Assert
        result.ShouldBe(matchingReleases.Select(release => release.Id).ToList(), ignoreOrder: true);
    }
}
