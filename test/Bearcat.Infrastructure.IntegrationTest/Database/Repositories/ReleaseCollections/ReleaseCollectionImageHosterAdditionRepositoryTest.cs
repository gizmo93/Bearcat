using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseCollections;

public class ReleaseCollectionImageHosterAdditionRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime CreatedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private ReleaseCollectionImageHosterAdditionRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private ImageHosterRegistration imageHosterRegistration = null!;
    private ImageHosterRegistration otherImageHosterRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleaseCollectionImageHosterAdditionRepository(ReadDbContext, DbContext);

        releaseGroup = new ReleaseGroup
        {
            Name = "Collection image hoster group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        imageHosterRegistration = CreateImageHosterRegistration("New image hoster");
        otherImageHosterRegistration = CreateImageHosterRegistration("Other image hoster");

        DbContext.AddRange(releaseGroup, imageHosterRegistration, otherImageHosterRegistration);
        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetCandidatesAsync_ReleaseCollectionsWithDifferentImageUploadConfigs_ReturnsWhetherTheImageHosterIsAlreadyPresent()
    {
        // Arrange
        var withoutImageUploadConfig = AddReleaseCollection("WithoutImageUploadConfig");
        var withSameRegistration = AddReleaseCollection("SameRegistration");

        withSameRegistration.ImageUploadConfigs.Add(
            CreateImageUploadConfig(imageHosterRegistration)
        );

        var withOtherRegistration = AddReleaseCollection("OtherRegistration");

        withOtherRegistration.ImageUploadConfigs.Add(
            CreateImageUploadConfig(otherImageHosterRegistration)
        );

        var withReleaseOwnedSameRegistration = AddReleaseCollection("ReleaseOwnedSameRegistration");

        var release = new Release
        {
            Name = "ReleaseOwnedSameRegistration.E01",
            CreatedAt = CreatedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseFolderPath = "/tmp/ReleaseOwnedSameRegistration.E01",
            ReleaseGroupId = releaseGroup.Id,
            ReleaseCollection = withReleaseOwnedSameRegistration,
        };

        release.ImageUploadConfigs.Add(CreateImageUploadConfig(imageHosterRegistration));
        DbContext.Releases.Add(release);
        var unselected = AddReleaseCollection("Unselected");
        unselected.ImageUploadConfigs.Add(CreateImageUploadConfig(imageHosterRegistration));
        await DbContext.SaveChangesAsync();

        // Act
        var candidates = await repository.GetCandidatesAsync(
            releaseCollectionIds:
            [
                withoutImageUploadConfig.Id,
                withSameRegistration.Id,
                withOtherRegistration.Id,
                withReleaseOwnedSameRegistration.Id,
            ],
            imageHosterRegistrationId: imageHosterRegistration.Id,
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates.ShouldBe(
            [
                new CollectionImageHosterAdditionCandidate(
                    withoutImageUploadConfig.Id,
                    IsAlreadyPresent: false
                ),
                new CollectionImageHosterAdditionCandidate(
                    withSameRegistration.Id,
                    IsAlreadyPresent: true
                ),
                new CollectionImageHosterAdditionCandidate(
                    withOtherRegistration.Id,
                    IsAlreadyPresent: false
                ),
                new CollectionImageHosterAdditionCandidate(
                    withReleaseOwnedSameRegistration.Id,
                    IsAlreadyPresent: false
                ),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task AddImageUploadConfigsAsync_ImageUploadConfigs_InsertsCoverOnlyCollectionRows()
    {
        // Arrange
        var firstReleaseCollection = AddReleaseCollection("First");
        var secondReleaseCollection = AddReleaseCollection("Second");
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var request = new ReleaseCollectionImageHosterAdditionRequest(
            ImageHosterRegistrationId: imageHosterRegistration.Id,
            Name: null,
            RequeueAffectedReleaseCollections: false
        );

        // Act
        await repository.AddImageUploadConfigsAsync(
            imageUploadConfigs:
            [
                request.CreateImageUploadConfig(firstReleaseCollection.Id, "Image config"),
                request.CreateImageUploadConfig(secondReleaseCollection.Id, "Image config"),
            ],
            cancellationToken: CancellationToken.None
        );

        // Assert
        var imageUploadConfigs = await ReadDbContext.ImageUploadConfigs.ToListAsync();

        imageUploadConfigs
            .Select(imageUploadConfig => imageUploadConfig.ReleaseCollectionId)
            .ShouldBe([firstReleaseCollection.Id, secondReleaseCollection.Id], ignoreOrder: true);

        imageUploadConfigs.ShouldAllBe(imageUploadConfig =>
            imageUploadConfig.ImageHosterRegistrationId == imageHosterRegistration.Id
            && imageUploadConfig.ReleaseId == null
            && imageUploadConfig.Name == "Image config"
            && imageUploadConfig.UploadCover
            && !imageUploadConfig.UploadScreenshots
            && !imageUploadConfig.UploadScreenshotGrid
        );
    }

    private ReleaseCollection AddReleaseCollection(string name)
    {
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroupId = releaseGroup.Id,
            Key = name.ToLowerInvariant(),
            Name = name,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = CreatedAt,
        };

        DbContext.ReleaseCollections.Add(releaseCollection);

        return releaseCollection;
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
