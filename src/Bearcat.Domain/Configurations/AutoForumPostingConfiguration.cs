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
}
