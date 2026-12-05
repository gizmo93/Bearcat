using Bearcat.Domain.Shared.ForumPostRendering;
using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;
using Bearcat.Domain.ValueObjects;
using Scriban.Runtime;

namespace Bearcat.Domain.UseCases.ManageReleases.NfoGeneration;

public class ReleaseNfoRenderSource(ReleaseForumPostRenderModelBuilder renderModelBuilder)
    : IForumPostRenderSource
{
    private static readonly IReadOnlyList<string> HiddenVariableNames =
    [
        "uploads",
        "link_crypters",
    ];

    public ForumPostTemplateType Type => ForumPostTemplateType.Nfo;

    public IReadOnlyList<ForumPostTemplateVariableNode> GetVariables()
    {
        return ForumPostTemplateVariableCatalog
            .GetVariables(typeof(ForumPostTemplateRenderModel))
            .Where(variable => !HiddenVariableNames.Contains(variable.Name))
            .ToList();
    }

    public async Task<ForumPostRenderGlobals?> BuildGlobalsAsync(
        int entityId,
        int? distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        var renderDataByReleaseId = await renderModelBuilder.BuildAsync(
            new Dictionary<int, ReleaseForumPostServiceLinks>
            {
                [entityId] = new ReleaseForumPostServiceLinks(
                    Uploads: [],
                    AllHostersLinkCrypters: [],
                    ImageLinks: []
                ),
            },
            cancellationToken
        );

        if (!renderDataByReleaseId.TryGetValue(entityId, out var renderData))
        {
            return null;
        }

        var scriptObject = new ScriptObject();

        scriptObject.Import(
            renderData.RenderModel,
            ForumPostTemplateVariableCatalog.ShouldExposeMember
        );

        foreach (var hiddenVariableName in HiddenVariableNames)
        {
            scriptObject.Remove(hiddenVariableName);
        }

        return new ForumPostRenderGlobals(
            Globals: scriptObject,
            BlockedReasons: [],
            CoverImageUrl: renderData.CoverImageUrl
        );
    }
}
