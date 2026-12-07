using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.Entities;

public class ForumPostingActivity
{
    public int Id { get; set; }

    public DateTime OccurredAt { get; set; }

    public int? ReleaseId { get; set; }

    public Release? Release { get; set; }

    public int? ReleaseCollectionId { get; set; }

    public ReleaseCollection? ReleaseCollection { get; set; }

    public string EntityName { get; set; } = null!;

    public int? DistributionSiteRegistrationId { get; set; }

    public DistributionSiteRegistration? DistributionSiteRegistration { get; set; }

    public string? DistributionSiteRegistrationName { get; set; }

    public ForumPostingActivityKind Kind { get; set; }

    public ForumPostingActivityTrigger Trigger { get; set; }

    public string? Url { get; set; }

    public string? ForumPostingRuleName { get; set; }

    public string? TargetPath { get; set; }

    public string? ErrorMessage { get; set; }
}
