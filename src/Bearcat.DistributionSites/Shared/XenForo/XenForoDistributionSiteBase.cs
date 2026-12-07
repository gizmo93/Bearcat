using System.Text.Json;
using Bearcat.Abstractions.ConfigurationFields;
using Bearcat.Abstractions.DistributionSite;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Abstractions.DistributionSite.Results;
using Bearcat.DistributionSites.Extensions;
using Bearcat.DistributionSites.Shared.XenForo.Api;

namespace Bearcat.DistributionSites.Shared.XenForo;

public abstract class XenForoDistributionSiteBase<TConfig>(IHttpClientFactory httpClientFactory)
    : IForumDistributionSite
    where TConfig : IXenForoDistributionSiteConfig
{
    private const string UserAgent =
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 "
        + "(KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public abstract string Name { get; }

    public virtual PostContentFormat ContentFormat => PostContentFormat.BBCode;

    public virtual IReadOnlyList<ConfigurationField> ConfigurationFields =>
        [
            new(
                nameof(IXenForoDistributionSiteConfig.Username),
                ConfigurationFieldType.Text,
                IsRequired: true
            ),
            new(
                nameof(IXenForoDistributionSiteConfig.Password),
                ConfigurationFieldType.Password,
                IsRequired: true
            ),
        ];

    protected virtual bool ShouldRemoveAttachmentsOnPostUpdate(TConfig config)
    {
        return false;
    }

    public abstract string GetBaseUrl(IDistributionSiteConfig config);

    public IDistributionSiteConfig DeserializeConfig(string serializedConfig)
    {
        return JsonSerializer.Deserialize<TConfig>(
            serializedConfig,
            XenForoConfigSerializerOptions.CaseInsensitivePropertyNames
        )
            ?? throw new InvalidOperationException(
                $"Could not deserialize the {typeof(TConfig).Name} configuration."
            );
    }

    public async Task<DistributionSiteLoginResult> LogInAsync(
        IDistributionSiteConfig config,
        CancellationToken cancellationToken
    )
    {
        var xenForoConfig = config.As<TConfig>();
        var sessionWithoutCookies = new DistributionSession(
            BaseUrl: GetBaseUrl(config),
            UserAgent: UserAgent,
            Cookies: [],
            AuthorizationHeader: null
        );

        using var client = CreateClient(sessionWithoutCookies);
        return await client.LogInAsync(
            username: xenForoConfig.Username,
            password: xenForoConfig.Password,
            cancellationToken: cancellationToken
        );
    }

    public async Task<bool> IsSessionValidAsync(
        DistributionSession session,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.IsLoggedInAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ForumTargetNode>> GetTargetHierarchyAsync(
        DistributionSession session,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.GetForumTreeAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ExistingThread>> FindExistingThreadsAsync(
        DistributionSession session,
        ForumTargetId target,
        string releaseName,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.SearchThreadsAsync(
            keywords: releaseName,
            forumUrl: target.Value,
            cancellationToken: cancellationToken
        );
    }

    public async Task<IReadOnlyList<ThreadPrefix>> GetThreadPrefixesAsync(
        DistributionSession session,
        ForumTargetId target,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.GetThreadPrefixesAsync(target.Value, cancellationToken);
    }

    public async Task<PreparedDraft> PrepareNewThreadDraftAsync(
        DistributionSession session,
        ForumTargetId target,
        string title,
        IReadOnlyList<string> prefixIds,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.PrepareNewThreadDraftAsync(
            forumUrl: target.Value,
            title: title,
            prefixIds: prefixIds,
            body: body,
            cancellationToken: cancellationToken
        );
    }

    public async Task<PreparedDraft> PrepareReplyDraftAsync(
        DistributionSession session,
        string threadUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.PrepareReplyDraftAsync(threadUrl, body, cancellationToken);
    }

    public async Task<SubmittedPost> SubmitNewThreadAsync(
        DistributionSession session,
        ForumTargetId target,
        string title,
        IReadOnlyList<string> prefixIds,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.SubmitNewThreadAsync(
            forumUrl: target.Value,
            title: title,
            prefixIds: prefixIds,
            message: body,
            cancellationToken: cancellationToken
        );
    }

    public async Task<SubmittedPost> SubmitReplyAsync(
        DistributionSession session,
        string threadUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.SubmitReplyAsync(threadUrl, body, cancellationToken);
    }

    public async Task<SubmittedPost> EditPostAsync(
        IDistributionSiteConfig config,
        DistributionSession session,
        string postedUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);
        return await client.EditPostAsync(
            postedUrl: postedUrl,
            message: body,
            removeExistingAttachments: ShouldRemoveAttachmentsOnPostUpdate(config.As<TConfig>()),
            cancellationToken: cancellationToken
        );
    }

    public ForumTargetId CreateForumTargetIdFromStoredValue(
        DistributionSession session,
        string storedTargetId
    )
    {
        var trimmed = storedTargetId.Trim();

        return trimmed.Length > 0 && trimmed.All(char.IsAsciiDigit)
            ? new ForumTargetId($"{session.BaseUrl.TrimEnd('/')}/forums/{trimmed}/")
            : new ForumTargetId(trimmed);
    }

    public async Task<string?> FindUrlOfSubmittedPostAsync(
        DistributionSession session,
        ForumTargetId target,
        bool isNewThread,
        string threadUrl,
        string title,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);

        var username = await client.GetLoggedInUsernameAsync(cancellationToken);
        if (username is null)
        {
            return null;
        }

        return isNewThread
            ? await client.FindNewThreadPostUrlAsync(
                forumUrl: target.Value,
                title: title,
                username: username,
                cancellationToken: cancellationToken
            )
            : await client.FindLatestPostUrlInThreadAsync(
                threadUrl: threadUrl,
                username: username,
                cancellationToken: cancellationToken
            );
    }

    public async Task<string?> FindPostOfLoggedInUserAsync(
        DistributionSession session,
        IReadOnlyList<string> threadUrls,
        CancellationToken cancellationToken
    )
    {
        using var client = CreateClient(session);

        var username = await client.GetLoggedInUsernameAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "Could not determine the logged in XenForo user."
            );

        foreach (var threadUrl in threadUrls)
        {
            var postUrl = await client.FindPostOfUserInThreadAsync(
                threadUrl: threadUrl,
                username: username,
                cancellationToken: cancellationToken
            );

            if (postUrl is not null)
            {
                return postUrl;
            }
        }

        return null;
    }

    private XenForoForumClient CreateClient(DistributionSession session)
    {
        var baseUri = new Uri(
            session.BaseUrl.EndsWith('/') ? session.BaseUrl : session.BaseUrl + "/"
        );
        return new XenForoForumClient(httpClientFactory, baseUri, session);
    }
}
