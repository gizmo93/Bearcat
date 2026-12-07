using Bearcat.Domain.Shared.ForumPosting;
using Bearcat.Domain.Shared.ForumPostRendering;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public sealed class FakeForumPostContentRenderer : IForumPostContentRenderer
{
    private readonly Lock stateLock = new();

    public string Content { get; init; } = "Rendered body";

    public List<string> Errors { get; init; } = [];

    public List<int> RenderedTemplateIds { get; } = [];

    public Task<ForumPostTemplateRenderResult> RenderAsync(
        int entityId,
        int forumPostTemplateId,
        int? distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            RenderedTemplateIds.Add(forumPostTemplateId);
        }

        return Task.FromResult(
            new ForumPostTemplateRenderResult(
                Content: Content,
                Errors: Errors,
                BlockedReasons: [],
                CoverImageUrl: null
            )
        );
    }
}
