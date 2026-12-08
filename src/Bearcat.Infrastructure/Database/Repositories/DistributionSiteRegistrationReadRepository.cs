using Bearcat.Abstractions.DistributionSite;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Shared.ForumPosting;
using Bearcat.Domain.UseCases.ManageDistributionSites.ReadModels;
using Bearcat.Domain.UseCases.ManageDistributionSites.Repositories;
using Bearcat.Domain.UseCases.ManageForumPostTemplates;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class DistributionSiteRegistrationReadRepository(
    IBearcatReadDbContext dbRead,
    IDistributionSiteFactory distributionSiteFactory
) : IDistributionSiteRegistrationReadRepository
{
    public async Task<IReadOnlyList<DistributionSiteRegistrationReadModel>> GetAllAsync(
        CancellationToken cancellationToken = default
    )
    {
        var distributionSitesByClassName = GetDistributionSitesByClassName();

        var registrations = await dbRead
            .DistributionSiteRegistrations.OrderBy(registration => registration.Name)
            .Select(registration => new
            {
                registration.Id,
                registration.Name,
                registration.DistributionSiteClassName,
                registration.IsActive,
                registration.HasUnreadableSecrets,
                registration.EnableAutomaticPosting,
                registration.EnableAutomaticPostUpdates,
                registration.StripDotsForThreadSearch,
                registration.MinimumSecondsBetweenPosts,
                PostingRuleCount = registration.PostingRules.Count,
            })
            .ToListAsync(cancellationToken);

        return registrations
            .Select(registration =>
                ToReadModel(
                    id: registration.Id,
                    name: registration.Name,
                    className: registration.DistributionSiteClassName,
                    isActive: registration.IsActive,
                    hasUnreadableSecrets: registration.HasUnreadableSecrets,
                    enableAutomaticPosting: registration.EnableAutomaticPosting,
                    enableAutomaticPostUpdates: registration.EnableAutomaticPostUpdates,
                    stripDotsForThreadSearch: registration.StripDotsForThreadSearch,
                    minimumSecondsBetweenPosts: registration.MinimumSecondsBetweenPosts,
                    postingRuleCount: registration.PostingRuleCount,
                    distributionSitesByClassName: distributionSitesByClassName
                )
            )
            .ToList();
    }

    public async Task<DistributionSiteRegistrationReadModel?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default
    )
    {
        var registration = await dbRead
            .DistributionSiteRegistrations.Where(registration => registration.Id == id)
            .Select(registration => new
            {
                registration.Id,
                registration.Name,
                registration.DistributionSiteClassName,
                registration.IsActive,
                registration.HasUnreadableSecrets,
                registration.EnableAutomaticPosting,
                registration.EnableAutomaticPostUpdates,
                registration.StripDotsForThreadSearch,
                registration.MinimumSecondsBetweenPosts,
                PostingRuleCount = registration.PostingRules.Count,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (registration is null)
        {
            return null;
        }

        return ToReadModel(
            id: registration.Id,
            name: registration.Name,
            className: registration.DistributionSiteClassName,
            isActive: registration.IsActive,
            hasUnreadableSecrets: registration.HasUnreadableSecrets,
            enableAutomaticPosting: registration.EnableAutomaticPosting,
            enableAutomaticPostUpdates: registration.EnableAutomaticPostUpdates,
            stripDotsForThreadSearch: registration.StripDotsForThreadSearch,
            minimumSecondsBetweenPosts: registration.MinimumSecondsBetweenPosts,
            postingRuleCount: registration.PostingRuleCount,
            distributionSitesByClassName: GetDistributionSitesByClassName()
        );
    }

    public async Task<int> GetForumPostingRuleCountAsync(
        int id,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead.ForumPostingRules.CountAsync(
            rule => rule.DistributionSiteRegistrationId == id,
            cancellationToken
        );
    }

    public async Task<DistributionSiteServiceRestrictions> GetServiceRestrictionsAsync(
        int id,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .DistributionSiteRegistrations.Where(registration => registration.Id == id)
            .Select(registration => new DistributionSiteServiceRestrictions(
                RequiredHosterClassNames: registration.RequiredHosterClassNames,
                ForbiddenHosterClassNames: registration.ForbiddenHosterClassNames,
                RequiredLinkCrypterClassNames: registration.RequiredLinkCrypterClassNames,
                ForbiddenLinkCrypterClassNames: registration.ForbiddenLinkCrypterClassNames,
                RequiredImageHosterClassNames: registration.RequiredImageHosterClassNames,
                ForbiddenImageHosterClassNames: registration.ForbiddenImageHosterClassNames
            ))
            .SingleAsync(cancellationToken);
    }

    private IReadOnlyDictionary<string, DistributionSiteDto> GetDistributionSitesByClassName()
    {
        return distributionSiteFactory
            .GetDistributionSites()
            .ToDictionary(distributionSite => distributionSite.ClassName);
    }

    private static DistributionSiteRegistrationReadModel ToReadModel(
        int id,
        string name,
        string className,
        bool isActive,
        bool hasUnreadableSecrets,
        bool enableAutomaticPosting,
        bool enableAutomaticPostUpdates,
        bool stripDotsForThreadSearch,
        int minimumSecondsBetweenPosts,
        int postingRuleCount,
        IReadOnlyDictionary<string, DistributionSiteDto> distributionSitesByClassName
    )
    {
        var distributionSite = distributionSitesByClassName[className];

        return new DistributionSiteRegistrationReadModel(
            DistributionSiteRegistrationId: id,
            Name: name,
            DistributionSiteClassName: className,
            DistributionSiteName: distributionSite.Name,
            Kind: distributionSite.Kind,
            TemplateOutputFormat: ForumPostTemplateOutputFormatMapper.MapFromContentFormat(
                distributionSite.ContentFormat
            ),
            IsActive: isActive,
            HasUnreadableSecrets: hasUnreadableSecrets,
            EnableAutomaticPosting: enableAutomaticPosting,
            EnableAutomaticPostUpdates: enableAutomaticPostUpdates,
            StripDotsForThreadSearch: stripDotsForThreadSearch,
            MinimumSecondsBetweenPosts: minimumSecondsBetweenPosts,
            PostingRuleCount: postingRuleCount
        );
    }
}
