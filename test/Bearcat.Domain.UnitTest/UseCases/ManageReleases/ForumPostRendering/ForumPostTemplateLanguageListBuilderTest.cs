using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.ManageReleases.ForumPostRendering;

public class ForumPostTemplateLanguageListBuilderTest
{
    [Test]
    public void BuildLanguageCodes_MixedStreamLanguages_ReturnsDistinctTwoLetterCodesWithPrimaryFirst()
    {
        // Arrange
        List<string?> streamLanguages = ["en", "de-DE", "ger", "und", null, "", "JA", "en-US"];

        // Act
        var languageCodes = ForumPostTemplateLanguageListBuilder.BuildLanguageCodes(
            streamLanguages,
            "de"
        );

        // Assert
        languageCodes.ShouldBe(["de", "en", "ja"]);
    }

    [Test]
    [TestCase("de", new[] { "Deutsch", "Englisch" })]
    [TestCase("en", new[] { "German", "English" })]
    [TestCase(null, new[] { "German", "English" })]
    public void BuildLanguageNames_PrimaryLanguageGiven_ReturnsNamesInPrimaryLanguageOrEnglish(
        string? primaryLanguageCode,
        string[] expectedNames
    )
    {
        // Act
        var languageNames = ForumPostTemplateLanguageListBuilder.BuildLanguageNames(
            ["de", "en"],
            primaryLanguageCode
        );

        // Assert
        languageNames.ShouldBe(expectedNames);
    }
}
