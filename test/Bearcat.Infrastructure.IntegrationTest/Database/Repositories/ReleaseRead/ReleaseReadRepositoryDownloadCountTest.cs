using Bearcat.Abstractions.Archiver;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Domain.Entities;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Moq;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseRead;

public class ReleaseReadRepositoryDownloadCountTest(DatabaseProvider databaseProvider)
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
    public async Task GetReleaseDownloadCountAsync_SumsHighestFileDownloadCountOfEveryUploadOfTheRelease()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Downloads.2026-GRP");
        var reuploadedUploadConfig = testData.AddUploadConfig(release, "Reuploaded");
        var firstUpload = testData.AddUpload(reuploadedUploadConfig, MidnightUtc, MidnightUtc);
        AddUploadedFile(firstUpload, "a.part1.rar", downloadCount: 5);
        AddUploadedFile(firstUpload, "a.part2.rar", downloadCount: null);
        AddUploadedFile(firstUpload, "a.part3.rar", downloadCount: 9);

        var reupload = testData.AddUpload(
            reuploadedUploadConfig,
            MidnightUtc.AddDays(1),
            MidnightUtc.AddDays(1)
        );

        AddUploadedFile(reupload, "b.part1.rar", downloadCount: 9);

        var popularUpload = testData.AddUpload(
            testData.AddUploadConfig(release, "Popular"),
            MidnightUtc,
            MidnightUtc
        );

        AddUploadedFile(popularUpload, "c.part1.rar", downloadCount: 40);
        AddUploadedFile(popularUpload, "c.part2.rar", downloadCount: 3);

        var uploadWithoutDownloadCounts = testData.AddUpload(
            testData.AddUploadConfig(release, "Without download counts"),
            MidnightUtc,
            MidnightUtc
        );

        AddUploadedFile(uploadWithoutDownloadCounts, "d.part1.rar", downloadCount: null);

        var otherReleaseUpload = testData.AddUpload(
            testData.AddUploadConfig(testData.AddRelease("Bearcat.Other.2026-GRP"), "Other"),
            MidnightUtc,
            MidnightUtc
        );

        AddUploadedFile(otherReleaseUpload, "e.part1.rar", downloadCount: 1000);
        await DbContext.SaveChangesAsync();

        // Act
        var releaseDownloadCount = await repository.GetReleaseDownloadCountAsync(release.Id);

        // Assert
        releaseDownloadCount
            .Uploads.Select(upload =>
                (upload.UploadId, upload.UploadTargetName, upload.HighestFileDownloadCount)
            )
            .ShouldBe([
                (popularUpload.Id, "Popular hoster", 40),
                (reupload.Id, "Reuploaded hoster", 9),
                (firstUpload.Id, "Reuploaded hoster", 9),
            ]);

        releaseDownloadCount.TotalDownloadCount.ShouldBe(58);
    }

    private void AddUploadedFile(Upload upload, string fullFileName, int? downloadCount)
    {
        var uploadedFile = testData.AddUploadedFile(
            upload,
            fullFileName,
            $"https://hoster/{fullFileName}"
        );

        uploadedFile.DownloadCount = downloadCount;
    }
}
