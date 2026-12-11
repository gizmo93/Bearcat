using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class ReleaseScreenshotReadRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    [TestCase("movie.iso", "sample.mkv", true)]
    [TestCase("movie.mkv", "extras.iso", false)]
    public async Task GetOverviewAsync_ReleaseWithMediaFiles_ReturnsWhetherLargestMediaFileIsDiscImage(
        string largestMediaFileRelativePath,
        string smallerMediaFileRelativePath,
        bool expectedMainMediaFileIsDiscImage
    )
    {
        // Arrange
        var release = new Release
        {
            Name = "Movie.2016.COMPLETE.BLURAY",
            CreatedAt = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Unspecified),
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/releases/Movie.2016.COMPLETE.BLURAY",
            ReleaseGroup = new ReleaseGroup
            {
                Name = "Group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
            MediaFiles =
            [
                new ReleaseMediaFile
                {
                    RelativePath = smallerMediaFileRelativePath,
                    SizeBytes = 50_000_000,
                    MediaInfoJson = "{}",
                    MediaInfoText = "General",
                },
                new ReleaseMediaFile
                {
                    RelativePath = largestMediaFileRelativePath,
                    SizeBytes = 22_927_310_848,
                    MediaInfoJson = "{}",
                    MediaInfoText = "General",
                },
            ],
        };
        DbContext.Releases.Add(release);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var overview = await new ReleaseScreenshotReadRepository(DbContext).GetOverviewAsync(
            release.Id,
            CancellationToken.None
        );

        // Assert
        overview.MainMediaFileIsDiscImage.ShouldBe(expectedMainMediaFileIsDiscImage);
    }
}
