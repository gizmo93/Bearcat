using Bearcat.Domain.UseCases.ManageReleases.Parsers;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.ManageReleases;

public class ExternalSubtitleLanguageParserTest
{
    [Test]
    public void ParseVobSubIndexLanguages_IdLines_ReturnsOneLanguagePerTrack()
    {
        // Arrange
        List<string> lines =
        [
            "# Language index in use",
            "langidx: 0",
            "",
            "# English",
            "id: en, index: 0",
            "# Decomment next line to activate alternative name in DirectVobSub / Windows Media Player 6.x",
            "# alt: English",
            "# Vob/Cell ID: 1, 1 (PTS: 0)",
            "timestamp: 00:00:21:880, filepos: 000000000",
            "id: de, index: 1",
            "id: --, index: 2",
            "id: , index: 3",
        ];

        // Act
        var languages = ExternalSubtitleLanguageParser.ParseVobSubIndexLanguages(lines);

        // Assert
        languages.ShouldBe(["en", "de", null, null]);
    }

    [Test]
    public void ParseVobSubIndexLanguages_NoIdLines_ReturnsSingleUnknownLanguage()
    {
        // Arrange
        List<string> lines = ["# VobSub index file, v7 (do not modify this line!)", "langidx: 0"];

        // Act
        var languages = ExternalSubtitleLanguageParser.ParseVobSubIndexLanguages(lines);

        // Assert
        languages.ShouldBe([null]);
    }

    [TestCase("/releases/Movie/Movie.de.srt", "de")]
    [TestCase("/releases/Movie/Subs/Movie.German.forced.srt", "de")]
    [TestCase("/releases/Movie/German.ass", "de")]
    [TestCase("/releases/Movie/Movie.eng.SDH.sup", "en")]
    [TestCase("/releases/Movie/Subs/watchable-passion-subs.srt", null)]
    [TestCase("/releases/Movie/Movie.2010.srt", null)]
    [TestCase("/releases/Movie/forced.srt", null)]
    public void ParseFileNameLanguage_FileName_ReturnsTwoLetterCodeOfLastToken(
        string filePath,
        string? expectedLanguage
    )
    {
        // Act
        var language = ExternalSubtitleLanguageParser.ParseFileNameLanguage(filePath);

        // Assert
        language.ShouldBe(expectedLanguage);
    }
}
