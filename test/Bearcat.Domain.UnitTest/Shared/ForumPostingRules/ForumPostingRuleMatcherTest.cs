using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared.ForumPostingRules;
using Bearcat.Domain.ValueObjects;
using Shouldly;

namespace Bearcat.Domain.UnitTest.Shared.ForumPostingRules;

public class ForumPostingRuleMatcherTest
{
    [Test]
    public void FindFirstMatch_SeveralMatchingRules_ReturnsLowestSortOrder()
    {
        // Arrange
        var rules = new List<ForumPostingRule>
        {
            CreateRule(id: 1, sortOrder: 2, condition: CreateResolutionCondition("R1080p")),
            CreateRule(
                id: 2,
                sortOrder: 0,
                condition: CreateResolutionCondition("R1080p", "R720p")
            ),
            CreateRule(id: 3, sortOrder: 1, condition: CreateResolutionCondition("R1080p")),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldNotBeNull().Id.ShouldBe(2);
    }

    [Test]
    public void FindFirstMatch_DisabledRule_IsSkipped()
    {
        // Arrange
        var rules = new List<ForumPostingRule>
        {
            CreateRule(
                id: 1,
                sortOrder: 0,
                condition: CreateResolutionCondition("R1080p"),
                isEnabled: false
            ),
            CreateRule(id: 2, sortOrder: 1, condition: CreateResolutionCondition("R1080p")),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldNotBeNull().Id.ShouldBe(2);
    }

    [Test]
    public void FindFirstMatch_ConditionJsonWithoutEmptyProperties_IsEvaluated()
    {
        // Arrange
        const string conditionJson = """
            {"kind":"all","children":[
                {"kind":"comparison","field":"Resolution","operator":"in","values":["R1080p","R720p"]},
                {"kind":"not","child":{"kind":"comparison","field":"PrimaryLanguage","operator":"equals","value":"German"}},
                {"kind":"any","children":[
                    {"kind":"comparison","field":"Season","operator":"isSet"},
                    {"kind":"comparison","field":"Year","operator":"greaterOrEqual","value":"2020"}
                ]}
            ]}
            """;
        var rules = new List<ForumPostingRule>
        {
            CreateRule(id: 1, sortOrder: 0, conditionJson: conditionJson),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldNotBeNull().Id.ShouldBe(1);
    }

    [Test]
    public void FindFirstMatch_NothingMatches_ReturnsNull()
    {
        // Arrange
        var rules = new List<ForumPostingRule>
        {
            CreateRule(id: 1, sortOrder: 0, condition: CreateResolutionCondition("R720p")),
            CreateRule(id: 2, sortOrder: 1, condition: CreateResolutionCondition("Sd")),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldBeNull();
    }

    [Test]
    public void FindFirstMatch_NoRules_ReturnsNull()
    {
        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: [],
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldBeNull();
    }

    [Test]
    public void FindFirstMatch_ReleaseEntityType_SkipsCollectionRules()
    {
        // Arrange
        var rules = new List<ForumPostingRule>
        {
            CreateRule(id: 1, sortOrder: 0, templateType: ForumPostTemplateType.ReleaseCollection),
            CreateRule(id: 2, sortOrder: 1, templateType: ForumPostTemplateType.Release),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.Release,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldNotBeNull().Id.ShouldBe(2);
    }

    [Test]
    public void FindFirstMatch_ReleaseCollectionEntityType_SkipsReleaseRules()
    {
        // Arrange
        var rules = new List<ForumPostingRule>
        {
            CreateRule(id: 1, sortOrder: 0, templateType: ForumPostTemplateType.Release),
            CreateRule(id: 2, sortOrder: 1, templateType: ForumPostTemplateType.ReleaseCollection),
        };

        // Act
        var match = ForumPostingRuleMatcher.FindFirstMatch(
            rules: rules,
            entityType: ForumPostTemplateType.ReleaseCollection,
            fieldValues: CreateFieldValues()
        );

        // Assert
        match.ShouldNotBeNull().Id.ShouldBe(2);
    }

    private static RuleCondition CreateResolutionCondition(params string[] resolutions)
    {
        return RuleConditionFactory.CreateMultiValueComparison(
            "Resolution",
            RuleConditionOperator.In,
            resolutions
        );
    }

    private static ForumPostingRule CreateRule(
        int id,
        int sortOrder,
        RuleCondition? condition = null,
        string? conditionJson = null,
        bool isEnabled = true,
        ForumPostTemplateType templateType = ForumPostTemplateType.Release
    )
    {
        return new ForumPostingRule
        {
            Id = id,
            SortOrder = sortOrder,
            Name = $"Rule {id}",
            ConditionJson = conditionJson
                ?? RuleConditionSerializer.Serialize(
                    condition ?? CreateResolutionCondition("R1080p")
                ),
            TargetNodeId = "42",
            TargetPathSnapshot = "Board > Movies > HD",
            ForumPostTemplateId = 1,
            ForumPostTemplate = new ForumPostTemplate { Id = 1, Type = templateType },
            PostMode = ForumPostPostMode.AlwaysNewThread,
            IsEnabled = isEnabled,
        };
    }

    private static RuleFieldValues CreateFieldValues()
    {
        return new RuleFieldValues(
            ReleaseName: "Some.Movie.2021.1080p.BluRay.REMUX-GROUP",
            Resolution: ReleaseResolution.R1080p,
            PrimaryLanguage: "English",
            MainVideoAudioLanguage: null,
            IsMultiLanguage: false,
            ContentType: ReleaseContentType.Movie,
            Platform: ReleasePlatform.Unknown,
            Source: ReleaseSource.BluRay,
            ReleaseGroupName: "Movies",
            ReleaseGroupToken: "GROUP",
            Year: 2021,
            Season: null,
            Episode: null,
            Genre: null
        );
    }
}
