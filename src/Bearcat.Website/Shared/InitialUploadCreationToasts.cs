using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using BlazorBlueprint.Components;
using Microsoft.Extensions.Localization;

namespace Bearcat.Website.Shared;

public static class InitialUploadCreationToasts
{
    public static void ShowResult(
        ToastService toastService,
        IStringLocalizer<UiResource> localizer,
        InitialUploadCreationResult result
    )
    {
        if (result is { CreatedUploadCount: 0, BlockedByQualityGateReleaseCount: 0 })
        {
            toastService.Info(localizer["NoInitialUploadsPending"]);
            return;
        }

        if (result.CreatedUploadCount == 0)
        {
            toastService.Error(
                result.BlockedByQualityGateReleaseCount == 1
                    ? localizer["InitialUploadsBlockedByQualityGate"]
                    : localizer[
                        "InitialUploadsBlockedByQualityGateMultipleReleases",
                        result.BlockedByQualityGateReleaseCount
                    ]
            );
            return;
        }

        if (result.BlockedByQualityGateReleaseCount == 0)
        {
            toastService.Success(
                result.CreatedUploadCount == 1
                    ? localizer["InitialUploadsCreatedOne"]
                    : localizer["InitialUploadsCreated", result.CreatedUploadCount]
            );
            return;
        }

        var message = (result.CreatedUploadCount, result.BlockedByQualityGateReleaseCount) switch
        {
            (1, 1) => localizer["InitialUploadsCreatedOneWithOneBlockedRelease"],
            (1, var blockedCount) => localizer[
                "InitialUploadsCreatedOneWithBlockedReleases",
                blockedCount
            ],
            (var createdCount, 1) => localizer[
                "InitialUploadsCreatedWithOneBlockedRelease",
                createdCount
            ],
            var (createdCount, blockedCount) => localizer[
                "InitialUploadsCreatedWithBlockedReleases",
                createdCount,
                blockedCount
            ],
        };

        toastService.Warning(message);
    }
}
