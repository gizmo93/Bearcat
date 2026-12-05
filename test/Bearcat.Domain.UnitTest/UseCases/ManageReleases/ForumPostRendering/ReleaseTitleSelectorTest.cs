using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.ManageReleases.ForumPostRendering;

public class ReleaseTitleSelectorTest
{
    private const string ReleaseName = "Rags.2012.German.EAC3.1080p.WebDL.x264-iND";

    [Test]
    public void SelectTitle_MetadataFromMediaDatabase_ReturnsMetadataTitle()
    {
        // Act
        var title = ReleaseTitleSelector.SelectTitle(
            releaseName: ReleaseName,
            info: null,
            metadata: CreateMetadata("Rags"),
            isMetadataFromMediaDatabase: true,
            classificationTitle: "Rags"
        );

        // Assert
        title.ShouldBe("Rags");
    }

    [Test]
    public void SelectTitle_MetadataTitleEqualsReleaseName_FallsBackToClassificationTitle()
    {
        // Act
        var title = ReleaseTitleSelector.SelectTitle(
            releaseName: ReleaseName,
            info: null,
            metadata: CreateMetadata("Rags 2012 German EAC3 1080p WebDL x264-iND"),
            isMetadataFromMediaDatabase: true,
            classificationTitle: "Rags"
        );

        // Assert
        title.ShouldBe("Rags");
    }

    [Test]
    public void SelectTitle_ManualMetadata_SkipsMetadataTitle()
    {
        // Act
        var title = ReleaseTitleSelector.SelectTitle(
            releaseName: ReleaseName,
            info: null,
            metadata: CreateMetadata("Manually typed title"),
            isMetadataFromMediaDatabase: false,
            classificationTitle: "Rags"
        );

        // Assert
        title.ShouldBe("Rags");
    }

    private static ReleaseMetadataReadModel CreateMetadata(string title)
    {
        return new ReleaseMetadataReadModel(
            MetadataDatabaseClassName: "TmdbMediaMetadataDatabase",
            Title: title,
            Genre: null,
            Description: null,
            CoverUrl: null,
            MetadataDatabaseUrl: null
        );
    }
}
