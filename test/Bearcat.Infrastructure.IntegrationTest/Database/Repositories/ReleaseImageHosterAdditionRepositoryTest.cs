using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class ReleaseImageHosterAdditionRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime CreatedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private ReleaseImageHosterAdditionRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private ImageHosterRegistration imageHosterRegistration = null!;
    private ImageHosterRegistration otherImageHosterRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleaseImageHosterAdditionRepository(ReadDbContext, DbContext);
        releaseGroup = new ReleaseGroup
        {
            Name = "Image hoster group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        imageHosterRegistration = CreateImageHosterRegistration("New image hoster");
        otherImageHosterRegistration = CreateImageHosterRegistration("Other image hoster");

        DbContext.AddRange(releaseGroup, imageHosterRegistration, otherImageHosterRegistration);
        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetCandidatesAsync_ReleasesWithDifferentImageUploadConfigs_ReturnsWhetherTheImageHosterIsAlreadyPresent()
    {
        // Arrange
        var withoutImageUploadConfig = AddRelease("WithoutImageUploadConfig");
        var withSameRegistration = AddRelease("SameRegistration");

        withSameRegistration.ImageUploadConfigs.Add(
            CreateImageUploadConfig(imageHosterRegistration)
        );

        var withOtherRegistration = AddRelease("OtherRegistration");

        withOtherRegistration.ImageUploadConfigs.Add(
            CreateImageUploadConfig(otherImageHosterRegistration)
        );

        var inCollectionWithSameRegistration = AddRelease("CollectionWithSameRegistration");

        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroupId = releaseGroup.Id,
            Key = "collection",
            Name = "Collection",
            CreatedAt = CreatedAt,
            Releases = [inCollectionWithSameRegistration],
        };

        releaseCollection.ImageUploadConfigs.Add(CreateImageUploadConfig(imageHosterRegistration));
        DbContext.ReleaseCollections.Add(releaseCollection);
        var unselected = AddRelease("Unselected");
        unselected.ImageUploadConfigs.Add(CreateImageUploadConfig(imageHosterRegistration));
        await DbContext.SaveChangesAsync();

        // Act
        var candidates = await repository.GetCandidatesAsync(
            releaseIds:
            [
                withoutImageUploadConfig.Id,
                withSameRegistration.Id,
                withOtherRegistration.Id,
                inCollectionWithSameRegistration.Id,
            ],
            imageHosterRegistrationId: imageHosterRegistration.Id,
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates.ShouldBe(
            [
                new ImageHosterAdditionCandidate(
                    withoutImageUploadConfig.Id,
                    IsAlreadyPresent: false
                ),
                new ImageHosterAdditionCandidate(withSameRegistration.Id, IsAlreadyPresent: true),
                new ImageHosterAdditionCandidate(withOtherRegistration.Id, IsAlreadyPresent: false),
                new ImageHosterAdditionCandidate(
                    inCollectionWithSameRegistration.Id,
                    IsAlreadyPresent: false
                ),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task AddImageUploadConfigsAsync_ImageUploadConfigs_InsertsAllRows()
    {
        // Arrange
        var firstRelease = AddRelease("First");
        var secondRelease = AddRelease("Second");
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var request = new ReleaseImageHosterAdditionRequest(
            ImageHosterRegistrationId: imageHosterRegistration.Id,
            Name: null,
            UploadCover: true,
            UploadScreenshots: false,
            UploadScreenshotGrid: true,
            RequeueAffectedReleases: false
        );

        // Act
        await repository.AddImageUploadConfigsAsync(
            imageUploadConfigs:
            [
                request.CreateImageUploadConfig(firstRelease.Id, "Image config"),
                request.CreateImageUploadConfig(secondRelease.Id, "Image config"),
            ],
            cancellationToken: CancellationToken.None
        );

        // Assert
        var imageUploadConfigs = await ReadDbContext.ImageUploadConfigs.ToListAsync();

        imageUploadConfigs
            .Select(imageUploadConfig => imageUploadConfig.ReleaseId)
            .ShouldBe([firstRelease.Id, secondRelease.Id], ignoreOrder: true);

        imageUploadConfigs.ShouldAllBe(imageUploadConfig =>
            imageUploadConfig.ImageHosterRegistrationId == imageHosterRegistration.Id
            && imageUploadConfig.ReleaseCollectionId == null
            && imageUploadConfig.Name == "Image config"
            && imageUploadConfig.UploadCover
            && !imageUploadConfig.UploadScreenshots
            && imageUploadConfig.UploadScreenshotGrid
        );
    }

    private Release AddRelease(string name)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = CreatedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.Movie,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private static ImageUploadConfig CreateImageUploadConfig(ImageHosterRegistration registration)
    {
        return new ImageUploadConfig
        {
            ImageHosterRegistration = registration,
            Name = registration.Name,
            UploadCover = true,
        };
    }

    private static ImageHosterRegistration CreateImageHosterRegistration(string name)
    {
        return new ImageHosterRegistration
        {
            Name = name,
            ImageHosterClassName = "ImgBox",
            SerializedConfig = "{}",
            IsActive = true,
        };
    }
}
