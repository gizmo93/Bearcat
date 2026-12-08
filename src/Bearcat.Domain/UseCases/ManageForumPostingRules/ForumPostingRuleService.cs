using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared.ForumPostingRules;
using Bearcat.Domain.UseCases.ManageForumPostingRules.Dto;
using Bearcat.Domain.UseCases.ManageForumPostingRules.Repositories;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageForumPostingRules;

public class ForumPostingRuleService(IForumPostingRuleWriteRepository writeRepository)
{
    public async Task<int> CreateAsync(
        int distributionSiteRegistrationId,
        ForumPostingRuleInput input,
        int? insertAfterForumPostingRuleId = null,
        CancellationToken cancellationToken = default
    )
    {
        await ValidateAsync(input, cancellationToken);

        var now = DateTime.UtcNow;

        int sortOrder;

        if (insertAfterForumPostingRuleId is null)
        {
            sortOrder = await writeRepository.GetNextSortOrderAsync(
                distributionSiteRegistrationId,
                cancellationToken
            );
        }
        else
        {
            var existingRules = await writeRepository.GetByDistributionSiteRegistrationAsync(
                distributionSiteRegistrationId,
                cancellationToken
            );
            var sourceRule = existingRules.FirstOrDefault(candidate =>
                candidate.Id == insertAfterForumPostingRuleId
            );

            if (sourceRule is null)
            {
                throw new ArgumentException(
                    $"The posting rule {insertAfterForumPostingRuleId} does not belong to the distribution site registration {distributionSiteRegistrationId}."
                );
            }

            foreach (
                var followingRule in existingRules.Where(candidate =>
                    candidate.SortOrder > sourceRule.SortOrder
                )
            )
            {
                followingRule.SortOrder++;
                followingRule.UpdatedAt = now;
            }

            sortOrder = sourceRule.SortOrder + 1;
        }

        var rule = new ForumPostingRule
        {
            DistributionSiteRegistrationId = distributionSiteRegistrationId,
            SortOrder = sortOrder,
            Name = input.Name.Trim(),
            ConditionJson = input.ConditionJson.Trim(),
            TargetNodeId = input.TargetNodeId.Trim(),
            TargetPathSnapshot = input.TargetPathSnapshot.Trim(),
            ThreadPrefixIds = NormalizeThreadPrefixIds(input.ThreadPrefixIds),
            ForumPostTemplateId = input.ForumPostTemplateId,
            PostMode = input.PostMode,
            IsEnabled = input.IsEnabled,
            CreatedAt = now,
            UpdatedAt = now,
        };

        writeRepository.Add(rule);
        await writeRepository.SaveChangesAsync(cancellationToken);

        return rule.Id;
    }

    public async Task UpdateAsync(
        int forumPostingRuleId,
        ForumPostingRuleInput input,
        CancellationToken cancellationToken = default
    )
    {
        await ValidateAsync(input, cancellationToken);

        var rule = await writeRepository.GetByIdAsync(forumPostingRuleId, cancellationToken);
        rule.Name = input.Name.Trim();
        rule.ConditionJson = input.ConditionJson.Trim();
        rule.TargetNodeId = input.TargetNodeId.Trim();
        rule.TargetPathSnapshot = input.TargetPathSnapshot.Trim();
        rule.ThreadPrefixIds = NormalizeThreadPrefixIds(input.ThreadPrefixIds);
        rule.ForumPostTemplateId = input.ForumPostTemplateId;
        rule.PostMode = input.PostMode;
        rule.IsEnabled = input.IsEnabled;
        rule.UpdatedAt = DateTime.UtcNow;

        await writeRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(
        int forumPostingRuleId,
        CancellationToken cancellationToken = default
    )
    {
        var rule = await writeRepository.GetByIdAsync(forumPostingRuleId, cancellationToken);
        writeRepository.Remove(rule);

        await writeRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task ReorderAsync(
        int distributionSiteRegistrationId,
        IReadOnlyList<int> orderedForumPostingRuleIds,
        CancellationToken cancellationToken = default
    )
    {
        var rules = await writeRepository.GetByDistributionSiteRegistrationAsync(
            distributionSiteRegistrationId,
            cancellationToken
        );
        var now = DateTime.UtcNow;

        for (var index = 0; index < orderedForumPostingRuleIds.Count; index++)
        {
            var rule = rules.FirstOrDefault(candidate =>
                candidate.Id == orderedForumPostingRuleIds[index]
            );

            if (rule is null)
            {
                throw new ArgumentException(
                    $"The posting rule {orderedForumPostingRuleIds[index]} does not belong to the distribution site registration {distributionSiteRegistrationId}."
                );
            }

            rule.SortOrder = index;
            rule.UpdatedAt = now;
        }

        await writeRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task ToggleIsEnabledAsync(
        int forumPostingRuleId,
        bool isEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var rule = await writeRepository.GetByIdAsync(forumPostingRuleId, cancellationToken);
        rule.IsEnabled = isEnabled;
        rule.UpdatedAt = DateTime.UtcNow;

        await writeRepository.SaveChangesAsync(cancellationToken);
    }

    private async Task ValidateAsync(
        ForumPostingRuleInput input,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            throw new ArgumentException("Name is required.");
        }

        if (string.IsNullOrWhiteSpace(input.TargetNodeId))
        {
            throw new ArgumentException("Target node id is required.");
        }

        var templateType = await writeRepository.GetForumPostTemplateTypeAsync(
            input.ForumPostTemplateId,
            cancellationToken
        );

        if (templateType is null)
        {
            throw new ArgumentException(
                $"The forum post template {input.ForumPostTemplateId} does not exist."
            );
        }

        if (templateType == ForumPostTemplateType.Nfo)
        {
            throw new ArgumentException(
                $"The forum post template {input.ForumPostTemplateId} is an NFO template and cannot be used for forum posts."
            );
        }

        var errors = RuleConditionValidator.ValidateJson(
            input.ConditionJson,
            RuleFieldCatalog.GetFields(templateType.Value)
        );

        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", errors));
        }
    }

    private static List<string> NormalizeThreadPrefixIds(IReadOnlyList<string> threadPrefixIds)
    {
        return threadPrefixIds
            .Where(threadPrefixId => !string.IsNullOrWhiteSpace(threadPrefixId))
            .Select(threadPrefixId => threadPrefixId.Trim())
            .Distinct()
            .ToList();
    }
}
