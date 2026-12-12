using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleaseCollections;
using Bearcat.Domain.ValueObjects;
using Shouldly;

namespace Bearcat.Domain.IntegrationTest.UseCases.ManageReleaseCollections;

public class ReleaseCollectionDetectionServiceTest
{
    [Test]
    public void Detect_SeriesEpisodePattern_GroupsSeasonRelease()
    {
        // Arrange
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        // Act
        var result = ReleaseCollectionDetectionService.Detect(
            "Hostage.S01E01.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            releaseTemplate
        );

        // Assert
        result.ShouldNotBeNull();
        result.Key.ShouldBe("hostage.s01.german.ac3.dl.1080p.web.x265.fun.mkv");
        result.Name.ShouldBe("Hostage.S01.German.AC3.DL.1080p.Web.x265-FuN.mkv");
    }

    [TestCase(
        "Archive.81.S01E01.GERMAN.DL.HDR.2160p.WEB.h265-KNOEDEL",
        "Archive.81.S01.GERMAN.DL.HDR.2160p.WEB.h265-KNOEDEL"
    )]
    [TestCase(
        "Zoey.101.S02E01.Zurueck.an.der.PCA.German.EAC3.DL.WEB-DL.h264-HQC",
        "Zoey.101.S02.German.EAC3.DL.WEB-DL.h264-HQC"
    )]
    [TestCase(
        "Rauls.S01E05.1080p.Netflix.WEB-DL.DDP5.1.H.264-M4gN3T0",
        "Rauls.S01.1080p.Netflix.WEB-DL.DDP5.1.H.264-M4gN3T0"
    )]
    [TestCase(
        "The.Kingdom.1994.S01E03.A.Foreign.Body.1080p.MUBI.WEB-DL.H.264.TRSub.DDP5.1-TSRG",
        "The.Kingdom.1994.S01.1080p.MUBI.WEB-DL.H.264.TRSub.DDP5.1-TSRG"
    )]
    [TestCase(
        "Secret.Amazon.Into.the.Wild.S01E01.1080p.ALL4.WEB-DL.AAC2.0.H.264-FUZEER",
        "Secret.Amazon.Into.the.Wild.S01.1080p.ALL4.WEB-DL.AAC2.0.H.264-FUZEER"
    )]
    [TestCase(
        "Some.Show.S01E02.The.Dual.River.1080p.ALL4.WEB-DL.AAC2.0.H.264-GRP",
        "Some.Show.S01.1080p.ALL4.WEB-DL.AAC2.0.H.264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.The.German.Job.German.DL.1080p.WEB.x264-GRP",
        "Some.Show.S01.German.DL.1080p.WEB.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Extended.Family.German.DL.1080p.WEB.x264-GRP",
        "Some.Show.S01.German.DL.1080p.WEB.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Lost.in.3D.German.DL.1080p.WEB.x264-GRP",
        "Some.Show.S01.German.DL.1080p.WEB.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Der.Mann.aus.dem.Web.German.720p.HDTV.x264-GRP",
        "Some.Show.S01.German.720p.HDTV.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Episode.Title.German.WS.dTV.XviD-GRP",
        "Some.Show.S01.German.WS.dTV.XviD-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.PROPER.German.720p.HDTV.x264-GRP",
        "Some.Show.S01.PROPER.German.720p.HDTV.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Episode.Title.NORDiC.1080p.WEB.x264-GRP",
        "Some.Show.S01.NORDiC.1080p.WEB.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Episode.Title.DD51.1080p.WEB.x264-GRP",
        "Some.Show.S01.DD51.1080p.WEB.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.German.1080p.BluRay.x264-GRP 12345678",
        "Some.Show.S01.German.1080p.BluRay.x264-GRP"
    )]
    [TestCase("Some.Show.S01E02.Unknown.Tag-GRP d3a811a5", "Some.Show.S01.Unknown.Tag-GRP")]
    [TestCase(
        "Kommissarin.Lund.S02E01.Das.Verbrechen.2.Teil.1.German.720p.BluRay.x264-GTVG",
        "Kommissarin.Lund.S02.German.720p.BluRay.x264-GTVG"
    )]
    [TestCase(
        "Penny.Dreadful.S03E07.Welt.der.Finsternis.German.DL.1080p.BluRay.x264-RSG",
        "Penny.Dreadful.S03.German.DL.1080p.BluRay.x264-RSG"
    )]
    [TestCase(
        "Penny.Dreadful.S03E08.Ewige.Nacht.German.DL.1080p.BluRay.x264-RSG",
        "Penny.Dreadful.S03.German.DL.1080p.BluRay.x264-RSG"
    )]
    [TestCase(
        "Severance.S02E04.Woes.Hollow.2160p.ATVP.WEB-DL.DDP5.1.H.265-NTb",
        "Severance.S02.2160p.ATVP.WEB-DL.DDP5.1.H.265-NTb"
    )]
    [TestCase(
        "Some.Show.S01E05.Episode.Title.REPACK.720p.HDTV.x264-GRP",
        "Some.Show.S01.REPACK.720p.HDTV.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E01.UNCUT.German.DL.1080p.BluRay.x264-GRP",
        "Some.Show.S01.UNCUT.German.DL.1080p.BluRay.x264-GRP"
    )]
    [TestCase(
        "Some.Show.S01E02.Das.Web.der.Luegen.German.DL.1080p.WEB.x264-GRP",
        "Some.Show.S01.German.DL.1080p.WEB.x264-GRP"
    )]
    [TestCase("Some.Show.S01E02.Episode.Title.XviD-GRP", "Some.Show.S01.XviD-GRP")]
    [TestCase("Some.Show.S01E02.Episode.Title.H.265-GRP", "Some.Show.S01.H.265-GRP")]
    [TestCase("Some.Show.S01E02.Episode.Title.DDP5.1.WEB-DL", "Some.Show.S01.DDP5.1.WEB-DL")]
    [TestCase(
        "Bad.Banks.S01E03.German.1080p.BluRay.x264-EXCiTED d3a811a5",
        "Bad.Banks.S01.German.1080p.BluRay.x264-EXCiTED"
    )]
    [TestCase("Some.Show.S01E02.x264-GRP 20261212", "Some.Show.S01.x264-GRP 20261212")]
    [TestCase("Some.Show.S01E02.Unknown.Tag-GRP", "Some.Show.S01.Unknown.Tag-GRP")]
    public void Detect_SeriesEpisodePattern_PreservesVariantWithOrWithoutEpisodeTitle(
        string releaseName,
        string expectedCollectionName
    )
    {
        // Arrange
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        // Act
        var result = ReleaseCollectionDetectionService.Detect(releaseName, releaseTemplate);

        // Assert
        result.ShouldNotBeNull();
        result.Name.ShouldBe(expectedCollectionName);
    }

    [Test]
    public void Detect_SeriesEpisodePattern_MixedEpisodeTitles_ReturnSameCollection()
    {
        // Arrange
        var template = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        // Act
        var first = ReleaseCollectionDetectionService.Detect(
            "Penny.Dreadful.S03E07.Welt.der.Finsternis.German.DL.1080p.BluRay.x264-RSG",
            template
        );
        var second = ReleaseCollectionDetectionService.Detect(
            "Penny.Dreadful.S03E08.German.DL.1080p.BluRay.x264-RSG",
            template
        );

        // Assert
        first.ShouldNotBeNull();
        first.Key.ShouldBe("penny.dreadful.s03.german.dl.1080p.bluray.x264.rsg");
        second.ShouldBe(first);
    }

    [TestCase("ATVP.1080p.WEB.x264-GRP", "NF.1080p.WEB.x264-GRP")]
    [TestCase("German.DL.720p.WEB.x264-GRP", "German.DL.1080p.WEB.x264-GRP")]
    [TestCase("x264-GRP", "x265-GRP")]
    [TestCase("German.x264-GRP", "German.x264-OTHER")]
    [TestCase("UNCUT.Special.German.x264-GRP", "German.x264-GRP")]
    public void Detect_SeriesEpisodePattern_DifferentVariants_ReturnDifferentKeysAndNames(
        string firstVariant,
        string secondVariant
    )
    {
        // Arrange
        var template = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        // Act
        var first = ReleaseCollectionDetectionService.Detect(
            $"Show.S01E01.Episode.Title.{firstVariant}",
            template
        );
        var second = ReleaseCollectionDetectionService.Detect(
            $"Show.S01E02.{secondVariant}",
            template
        );

        // Assert
        first.ShouldNotBeNull();
        second.ShouldNotBeNull();
        first.Name.ShouldBe($"Show.S01.{firstVariant}");
        second.Name.ShouldBe($"Show.S01.{secondVariant}");
        first.Key.ShouldNotBe(second.Key);
    }

    [Test]
    public void Detect_DisabledMode_ReturnsNull()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.Disabled,
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "Hostage.S01E01.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            releaseTemplate
        );

        result.ShouldBeNull();
    }

    [Test]
    public void Detect_SeriesEpisodePattern_NoEpisodeMarker_ReturnsNull()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "Hostage.German.BluRay.1080p.x265-FuN.mkv",
            releaseTemplate
        );

        result.ShouldBeNull();
    }

    [Test]
    public void Detect_SeriesEpisodePattern_CustomTemplates_UsesCustomKeyAndName()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
            ReleaseCollectionKeyTemplate = "{title:dotToSpace}.s{season}",
            ReleaseCollectionNameTemplate = "{title:dotToSpace} S{season}",
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "Dark.S02E05.German.DL.1080p.BluRay.x265-FuN",
            releaseTemplate
        );

        result.ShouldNotBeNull();
        result.Key.ShouldBe("dark.s02");
        result.Name.ShouldBe("Dark S02");
    }

    [Test]
    public void Detect_CustomRegex_MatchingRelease_ReturnsExpectedKeyAndName()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.CustomRegex,
            ReleaseCollectionPattern = @"^(?<title>.+?)\.(?<year>\d{4})\.German",
            ReleaseCollectionKeyTemplate = "{title}.{year}",
            ReleaseCollectionNameTemplate = "{title:dotToSpace} ({year})",
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "The.Dark.Knight.2008.German.DL.1080p.BluRay.x265-FuN",
            releaseTemplate
        );

        result.ShouldNotBeNull();
        result.Key.ShouldBe("the.dark.knight.2008");
        result.Name.ShouldBe("The Dark Knight (2008)");
    }

    [Test]
    public void Detect_CustomRegex_PatternNotConfigured_ReturnsNull()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.CustomRegex,
            ReleaseCollectionPattern = null,
            ReleaseCollectionKeyTemplate = "{title}",
            ReleaseCollectionNameTemplate = "{title}",
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "Hostage.S01E01.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            releaseTemplate
        );

        result.ShouldBeNull();
    }

    [Test]
    public void Detect_CustomRegex_NonMatchingRelease_ReturnsNull()
    {
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.CustomRegex,
            ReleaseCollectionPattern = @"^(?<title>.+?)\.S\d{2}E\d{2}",
            ReleaseCollectionKeyTemplate = "{title}",
            ReleaseCollectionNameTemplate = "{title}",
        };

        var result = ReleaseCollectionDetectionService.Detect(
            "The.Dark.Knight.2008.German.DL.1080p.BluRay.x265-FuN",
            releaseTemplate
        );

        result.ShouldBeNull();
    }
}
