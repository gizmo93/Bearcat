using Bearcat.Abstractions.Configurations;

namespace Bearcat.Domain.Configurations;

[ApplicationConfiguration(
    "AutoForumPosting",
    "AutoForumPostingConfiguration",
    "AutoForumPostingConfigurationDescription"
)]
public class AutoForumPostingConfiguration : IApplicationConfiguration
{
    [ApplicationConfigurationProperty(
        "MaxParallelDistributionSites",
        "MaxParallelDistributionSitesDescription"
    )]
    public int MaxParallelDistributionSites { get; set; } = 4;

    [ApplicationConfigurationProperty("ActivityRetentionDays", "ActivityRetentionDaysDescription")]
    [ApplicationConfigurationUnit(ApplicationConfigurationUnit.Days)]
    public int ActivityRetentionDays { get; set; } = 90;
}
