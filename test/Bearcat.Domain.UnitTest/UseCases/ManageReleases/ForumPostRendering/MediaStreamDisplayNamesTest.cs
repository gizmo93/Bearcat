using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.ManageReleases.ForumPostRendering;

public class MediaStreamDisplayNamesTest
{
    [Test]
    public void BuildSubtitleSummary_ForcedMarkedOnlyInTitle_GroupsForcedAndFullPerLanguage()
    {
        // Arrange
        List<ReleaseSubtitleStreamReadModel> subtitleStreams =
        [
            CreateSubtitleStream(language: "de", title: "German Forced", codecId: "S_TEXT/UTF8"),
            CreateSubtitleStream(language: "de", title: null, codecId: "S_TEXT/UTF8"),
            CreateSubtitleStream(language: "en", title: null, codecId: "S_TEXT/UTF8"),
        ];

        // Act
        var summary = MediaStreamDisplayNames.BuildSubtitleSummary(subtitleStreams);

        // Assert
        summary.ShouldBe("German Forced / Full, English Full (SRT)");
    }

    [Test]
    public void BuildSubtitleSummary_NoForcedStreams_ListsLanguagesWithDuplicateCounts()
    {
        // Arrange
        List<string> languages = ["de", "en", "en", "es", "fr", "it", "nl", "pt", "th", "tr"];

        var subtitleStreams = languages
            .Select(language =>
                CreateSubtitleStream(
                    language: language,
                    title: "Subtitle",
                    codecId: "S_TEXT/WEBVTT"
                )
            )
            .ToList();

        // Act
        var summary = MediaStreamDisplayNames.BuildSubtitleSummary(subtitleStreams);

        // Assert
        summary.ShouldBe(
            "German, English (2x), Spanish, French, Italian, Dutch, Portuguese, Thai, Turkish (WebVTT)"
        );
    }

    [TestCase("AC-3", "Dolby Digital", "AC3")]
    [TestCase("E-AC-3", "Dolby Digital Plus", "E-AC3")]
    [TestCase("E-AC-3", "Dolby Digital Plus with Dolby Atmos", "E-AC3 Atmos")]
    [TestCase("AAC", "LC", "AAC")]
    [TestCase("DTS", "DTS-HD Master Audio", "DTS-HD MA")]
    [TestCase("MLP FBA", "Dolby TrueHD with Dolby Atmos", "TrueHD Atmos")]
    [TestCase("FLAC", null, "FLAC")]
    public void GetAudioCodecShortName_KnownCodec_ReturnsShortName(
        string codec,
        string? profile,
        string expectedShortName
    )
    {
        // Act
        var shortName = MediaStreamDisplayNames.GetAudioCodecShortName(codec, profile);

        // Assert
        shortName.ShouldBe(expectedShortName);
    }

    [TestCase(1, "1.0")]
    [TestCase(2, "2.0")]
    [TestCase(6, "5.1")]
    [TestCase(8, "7.1")]
    [TestCase(3, "3ch")]
    [TestCase(null, "")]
    public void GetChannelsShortName_ChannelCount_ReturnsLayoutName(
        int? channels,
        string expectedShortName
    )
    {
        // Act
        var shortName = MediaStreamDisplayNames.GetChannelsShortName(channels);

        // Assert
        shortName.ShouldBe(expectedShortName);
    }

    private static ReleaseSubtitleStreamReadModel CreateSubtitleStream(
        string language,
        string? title,
        string codecId
    )
    {
        return new ReleaseSubtitleStreamReadModel(
            StreamIndex: 0,
            Codec: "UTF-8",
            CodecId: codecId,
            IsDefault: false,
            Forced: false,
            Language: language,
            Title: title
        );
    }
}
