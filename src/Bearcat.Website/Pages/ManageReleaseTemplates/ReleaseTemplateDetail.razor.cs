using Bearcat.Domain.UseCases.ManageReleaseTemplates;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.ArchiveConfigTemplates;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.CollectionImageUploadConfigTemplates;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.Duplication;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.ImageUploadConfigTemplates;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.ReadModels;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.UploadConfigLinkCrypterTemplates;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.UploadConfigTemplates;
using Bearcat.Domain.UseCases.ManageUploadConfigs.Dto;
using Bearcat.Domain.UseCases.ManageUploadConfigs.UploadSources;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Pages.ManageReleaseScreenshots;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using Bearcat.Website.Shared.ImageUploadConfigSettings;
using Bearcat.Website.Shared.LinkCrypterSettings;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleaseTemplates;

public partial class ReleaseTemplateDetail(
    DialogService dialogService,
    ToastService toastService,
    NavigationManager navigationManager,
    IScopedOperationRunner operationRunner
) : ComponentBase
{
    [Parameter]
    public int ReleaseTemplateId { get; set; }

    private ReleaseTemplateDetailReadModel releaseTemplate = null!;
    private bool isInitialized;

    protected override async Task OnParametersSetAsync()
    {
        await LoadReleaseTemplateAsync();
    }

    private bool AllowsVideoFileUploads =>
        UploadSourceValidator.AllowsVideoFileUploads(
            releaseTemplate.ReleaseType,
            releaseTemplate.ReleaseContentType
        );

    private string ArchiveConfigTemplateGridClass =>
        releaseTemplate.ReleaseType is ReleaseType.Managed
            ? "lg:grid-cols-[minmax(0,1fr)_150px_minmax(0,1.3fr)_minmax(0,0.8fr)_minmax(0,1fr)_84px]"
            : "lg:grid-cols-[minmax(0,1fr)_150px_minmax(0,1.45fr)_minmax(0,0.8fr)_84px]";

    private async Task LoadReleaseTemplateAsync()
    {
        var detail = await operationRunner.RunAsync(
            (IReleaseTemplateReadRepository repository) =>
                repository.GetDetailAsync(ReleaseTemplateId)
        );

        if (detail is null)
        {
            navigationManager.NotFound();
            return;
        }

        releaseTemplate = detail;
        isInitialized = true;
    }

    private async Task ShowEditTemplateDialogAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditReleaseTemplateDialog.FormModel)] = new ReleaseTemplateFormModel
            {
                ReleaseTemplateId = releaseTemplate.ReleaseTemplateId,
                Name = releaseTemplate.Name,
                ReleaseType = releaseTemplate.ReleaseType,
                ReleaseContentType = releaseTemplate.ReleaseContentType,
                ReleaseGroupId = releaseTemplate.ReleaseGroupId,
                UseReleaseCollections =
                    releaseTemplate.ReleaseCollectionDetectionMode
                        is not ReleaseCollectionDetectionMode.Disabled,
                ReleaseCollectionDetectionMode = releaseTemplate.ReleaseCollectionDetectionMode
                    is not ReleaseCollectionDetectionMode.Disabled
                    ? releaseTemplate.ReleaseCollectionDetectionMode
                    : ReleaseCollectionDetectionMode.SeriesEpisodePattern,
                ReleaseCollectionPattern = releaseTemplate.ReleaseCollectionPattern,
                ReleaseCollectionKeyTemplate = releaseTemplate.ReleaseCollectionKeyTemplate,
                ReleaseCollectionNameTemplate = releaseTemplate.ReleaseCollectionNameTemplate,
                ScreenshotSettings = new ReleaseScreenshotSettingsFormModel
                {
                    CreateScreenshots = releaseTemplate.CreateScreenshots,
                    ScreenshotCount = releaseTemplate.ScreenshotCount,
                    CreateScreenshotGrid = releaseTemplate.CreateScreenshotGrid,
                    ScreenshotGridColumns = releaseTemplate.ScreenshotGridColumns,
                    ScreenshotGridRows = releaseTemplate.ScreenshotGridRows,
                },
                IsEdit = true,
            },
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditReleaseTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["EditNamedItem", releaseTemplate.Name],
                Description = L["ReleaseTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DuplicateTemplateAsync()
    {
        var existingReleaseTemplates = await operationRunner.RunAsync(
            (IReleaseTemplateReadRepository repository) => repository.GetAllAsync()
        );

        var copyName = CopyNameGenerator.CreateCopyName(
            releaseTemplate.Name,
            existingReleaseTemplates.Select(template => template.Name).ToList(),
            L["CopyName"],
            L["NumberedCopyName"]
        );

        var duplicatedReleaseTemplateId = await operationRunner.RunAsync(
            (ReleaseTemplateCopyService service) =>
                service.CopyAsync(releaseTemplate.ReleaseTemplateId, copyName)
        );
        navigationManager.NavigateTo($"/release-templates/{duplicatedReleaseTemplateId}");
    }

    private async Task DeleteTemplateAsync()
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", releaseTemplate.Name],
            L["DeleteReleaseTemplateConfirmation", releaseTemplate.Name],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (ReleaseTemplateService service) =>
                service.DeleteAsync(releaseTemplate.ReleaseTemplateId)
        );
        navigationManager.NavigateTo("/release-templates");
    }

    private async Task ShowAddArchiveConfigDialogAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditArchiveConfigTemplateDialog.ReleaseTemplateId)] = ReleaseTemplateId,
            [nameof(CreateOrEditArchiveConfigTemplateDialog.FormModel)] =
                new ArchiveConfigTemplateFormModel(),
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditArchiveConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddArchiveConfiguration"],
                Description = L["ArchiveConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task ShowEditArchiveConfigDialogAsync(
        ArchiveConfigTemplateReadModel archiveConfig
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditArchiveConfigTemplateDialog.ReleaseTemplateId)] = ReleaseTemplateId,
            [nameof(CreateOrEditArchiveConfigTemplateDialog.ArchiveConfigTemplateId)] =
                archiveConfig.ArchiveConfigTemplateId,
            [nameof(CreateOrEditArchiveConfigTemplateDialog.FormModel)] =
                new ArchiveConfigTemplateFormModel
                {
                    Name = archiveConfig.Name,
                    ArchiverName = archiveConfig.ArchiverName,
                    ArchiveFilesBasePath = archiveConfig.ArchiveFilesBasePath,
                    ArchivePassword = archiveConfig.ArchivePassword,
                    ArchiveFileSizeMb = archiveConfig.ArchiveFileSizeMb,
                    UseReleaseNameAsArchiveName = archiveConfig.UseReleaseNameAsArchiveName,
                    PackReleaseFolderAsRootFolder = archiveConfig.PackReleaseFolderAsRootFolder,
                    CreateNonceFile = archiveConfig.CreateNonceFile,
                    AdditionalArchiveContentIds = archiveConfig
                        .AdditionalArchiveContents.Select(content =>
                            content.AdditionalArchiveContentId
                        )
                        .ToList(),
                    IsEdit = true,
                },
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditArchiveConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["EditNamedItem", archiveConfig.Name],
                Description = L["ArchiveConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DeleteArchiveConfigTemplateAsync(
        ArchiveConfigTemplateReadModel archiveConfig
    )
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", archiveConfig.Name],
            L["DeleteArchiveConfigTemplateConfirmation", archiveConfig.Name],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (ArchiveConfigTemplateService service) =>
                service.DeleteAsync(archiveConfig.ArchiveConfigTemplateId)
        );
        await LoadReleaseTemplateAsync();
    }

    private async Task ShowAddUploadConfigDialogAsync()
    {
        if (
            releaseTemplate.ReleaseType is ReleaseType.Unmanaged
            && releaseTemplate.ArchiveConfigTemplates.Count == 0
        )
        {
            await operationRunner.RunAsync(
                (ReleaseTemplateService service) =>
                    service.AddUnmanagedArchiveConfigTemplateIfMissingAsync(ReleaseTemplateId)
            );
            await LoadReleaseTemplateAsync();
        }

        var hasArchiveConfigTemplates = releaseTemplate.ArchiveConfigTemplates.Count > 0;

        if (!hasArchiveConfigTemplates && !AllowsVideoFileUploads)
        {
            toastService.Error(L["CreateArchiveConfigTemplateFirst"]);
            return;
        }

        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditUploadConfigTemplateDialog.ReleaseTemplateId)] = ReleaseTemplateId,
            [nameof(CreateOrEditUploadConfigTemplateDialog.FormModel)] =
                new UploadConfigTemplateFormModel
                {
                    UploadSource = hasArchiveConfigTemplates
                        ? UploadSource.ArchiveFiles
                        : UploadSource.VideoFiles,
                    ArchiveConfigTemplateId = releaseTemplate
                        .ArchiveConfigTemplates.FirstOrDefault()
                        ?.ArchiveConfigTemplateId,
                },
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditUploadConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddUploadConfig"],
                Description = L["UploadConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task ShowEditUploadConfigDialogAsync(UploadConfigTemplateReadModel uploadConfig)
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditUploadConfigTemplateDialog.ReleaseTemplateId)] = ReleaseTemplateId,
            [nameof(CreateOrEditUploadConfigTemplateDialog.UploadConfigTemplateId)] =
                uploadConfig.UploadConfigTemplateId,
            [nameof(CreateOrEditUploadConfigTemplateDialog.FormModel)] =
                new UploadConfigTemplateFormModel
                {
                    Name = uploadConfig.Name,
                    UploadSource = uploadConfig.UploadSource,
                    UploadTarget = UploadTarget.FromIds(
                        uploadConfig.HosterRegistrationId,
                        uploadConfig.HosterAccountPoolId
                    ),
                    ArchiveConfigTemplateId = uploadConfig.ArchiveConfigTemplateId,
                    PremiumOnlyDownload = uploadConfig.PremiumOnlyDownload,
                    CollectionUploadSlotKey = uploadConfig.CollectionUploadSlotKey,
                    CollectionUploadSlotName = uploadConfig.CollectionUploadSlotName,
                    CollectionUploadSlotIsRequired = uploadConfig.CollectionUploadSlotIsRequired,
                    CollectionUploadSlotPasswordPolicy =
                        uploadConfig.CollectionUploadSlotPasswordPolicy,
                    CollectionUploadSlotExpectedArchivePassword =
                        uploadConfig.CollectionUploadSlotExpectedArchivePassword,
                    IsEdit = true,
                },
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditUploadConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["EditNamedItem", uploadConfig.DisplayName],
                Description = L["UploadConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DeleteUploadConfigTemplateAsync(UploadConfigTemplateReadModel uploadConfig)
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", uploadConfig.DisplayName],
            L["DeleteUploadConfigTemplateConfirmation", uploadConfig.DisplayName],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (UploadConfigTemplateService service) =>
                service.DeleteAsync(uploadConfig.UploadConfigTemplateId)
        );
        await LoadReleaseTemplateAsync();
    }

    private async Task ShowAddImageUploadConfigDialogAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditImageUploadConfigTemplateDialog.ReleaseTemplateId)] =
                ReleaseTemplateId,
            [nameof(CreateOrEditImageUploadConfigTemplateDialog.FormModel)] =
                new ImageUploadConfigSettingsFormModel(),
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditImageUploadConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddImageUploadConfig"],
                Description = L["ImageUploadConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task ShowEditImageUploadConfigDialogAsync(
        ImageUploadConfigTemplateReadModel imageUploadConfig
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditImageUploadConfigTemplateDialog.ReleaseTemplateId)] =
                ReleaseTemplateId,
            [nameof(CreateOrEditImageUploadConfigTemplateDialog.ImageUploadConfigTemplateId)] =
                imageUploadConfig.ImageUploadConfigTemplateId,
            [nameof(CreateOrEditImageUploadConfigTemplateDialog.FormModel)] =
                new ImageUploadConfigSettingsFormModel
                {
                    Name = imageUploadConfig.Name,
                    ImageHosterRegistrationId = imageUploadConfig.ImageHosterRegistrationId,
                    UploadCover = imageUploadConfig.UploadCover,
                    UploadScreenshots = imageUploadConfig.UploadScreenshots,
                    UploadScreenshotGrid = imageUploadConfig.UploadScreenshotGrid,
                },
        };

        var dialog = await dialogService.OpenAsync<CreateOrEditImageUploadConfigTemplateDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["EditNamedItem", imageUploadConfig.DisplayName],
                Description = L["ImageUploadConfigTemplateDialogDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
                PreventClose = true,
            }
        );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DeleteImageUploadConfigTemplateAsync(
        ImageUploadConfigTemplateReadModel imageUploadConfig
    )
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", imageUploadConfig.DisplayName],
            L["DeleteImageUploadConfigTemplateConfirmation", imageUploadConfig.DisplayName],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (ImageUploadConfigTemplateService service) =>
                service.DeleteAsync(imageUploadConfig.ImageUploadConfigTemplateId)
        );
        await LoadReleaseTemplateAsync();
    }

    private async Task ShowAddCollectionImageUploadConfigDialogAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditCollectionImageUploadConfigTemplateDialog.ReleaseTemplateId)] =
                ReleaseTemplateId,
            [nameof(CreateOrEditCollectionImageUploadConfigTemplateDialog.FormModel)] =
                new ImageUploadConfigSettingsFormModel(),
        };

        var dialog =
            await dialogService.OpenAsync<CreateOrEditCollectionImageUploadConfigTemplateDialog>(
                parameters,
                new DialogOpenOptions
                {
                    Title = L["AddCollectionImageUploadConfig"],
                    Description = L["CollectionImageUploadConfigTemplateDialogDescription"],
                    Size = DialogSize.Large,
                    ShowClose = true,
                    PreventClose = true,
                }
            );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task ShowEditCollectionImageUploadConfigDialogAsync(
        ImageUploadConfigTemplateReadModel imageUploadConfig
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditCollectionImageUploadConfigTemplateDialog.ReleaseTemplateId)] =
                ReleaseTemplateId,
            [
                nameof(
                    CreateOrEditCollectionImageUploadConfigTemplateDialog.CollectionImageUploadConfigTemplateId
                )
            ] = imageUploadConfig.ImageUploadConfigTemplateId,
            [nameof(CreateOrEditCollectionImageUploadConfigTemplateDialog.FormModel)] =
                new ImageUploadConfigSettingsFormModel
                {
                    Name = imageUploadConfig.Name,
                    ImageHosterRegistrationId = imageUploadConfig.ImageHosterRegistrationId,
                },
        };

        var dialog =
            await dialogService.OpenAsync<CreateOrEditCollectionImageUploadConfigTemplateDialog>(
                parameters,
                new DialogOpenOptions
                {
                    Title = L["EditNamedItem", imageUploadConfig.DisplayName],
                    Description = L["CollectionImageUploadConfigTemplateDialogDescription"],
                    Size = DialogSize.Large,
                    ShowClose = true,
                    PreventClose = true,
                }
            );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DeleteCollectionImageUploadConfigTemplateAsync(
        ImageUploadConfigTemplateReadModel imageUploadConfig
    )
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", imageUploadConfig.DisplayName],
            L["DeleteImageUploadConfigTemplateConfirmation", imageUploadConfig.DisplayName],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (CollectionImageUploadConfigTemplateService service) =>
                service.DeleteAsync(imageUploadConfig.ImageUploadConfigTemplateId)
        );
        await LoadReleaseTemplateAsync();
    }

    private async Task ShowAddLinkCrypterDialogAsync(UploadConfigTemplateReadModel uploadConfig)
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditUploadConfigLinkCrypterTemplateDialog.UploadConfigTemplateId)] =
                uploadConfig.UploadConfigTemplateId,
            [nameof(CreateOrEditUploadConfigLinkCrypterTemplateDialog.FormModel)] =
                new LinkCrypterSettingsFormModel
                {
                    ContainerScope = string.IsNullOrWhiteSpace(uploadConfig.CollectionUploadSlotKey)
                        ? LinkCrypterContainerScope.Release
                        : LinkCrypterContainerScope.ReleaseCollection,
                },
        };

        var dialog =
            await dialogService.OpenAsync<CreateOrEditUploadConfigLinkCrypterTemplateDialog>(
                parameters,
                new DialogOpenOptions
                {
                    Title = L["AddLinkCrypter"],
                    Description = L["LinkCrypterTemplateDialogDescription"],
                    Size = DialogSize.Large,
                    ShowClose = true,
                    PreventClose = true,
                }
            );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task ShowEditLinkCrypterDialogAsync(
        UploadConfigTemplateReadModel uploadConfig,
        UploadConfigLinkCrypterTemplateReadModel linkCrypter
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(CreateOrEditUploadConfigLinkCrypterTemplateDialog.UploadConfigTemplateId)] =
                uploadConfig.UploadConfigTemplateId,
            [
                nameof(
                    CreateOrEditUploadConfigLinkCrypterTemplateDialog.UploadConfigLinkCrypterTemplateId
                )
            ] = linkCrypter.UploadConfigLinkCrypterTemplateId,
            [nameof(CreateOrEditUploadConfigLinkCrypterTemplateDialog.FormModel)] =
                new LinkCrypterSettingsFormModel
                {
                    LinkCrypterRegistrationId = linkCrypter.LinkCrypterRegistrationId,
                    ContainerScope = linkCrypter.ContainerScope,
                    Password = linkCrypter.Password,
                    EnableCaptcha = linkCrypter.EnableCaptcha,
                    EnableContainerDownload = linkCrypter.EnableContainerDownload,
                    EnableClickAndLoad = linkCrypter.EnableClickAndLoad,
                },
        };

        var dialog =
            await dialogService.OpenAsync<CreateOrEditUploadConfigLinkCrypterTemplateDialog>(
                parameters,
                new DialogOpenOptions
                {
                    Title = L["EditNamedItem", linkCrypter.LinkCrypterRegistrationName],
                    Description = L["LinkCrypterTemplateDialogDescription"],
                    Size = DialogSize.Large,
                    ShowClose = true,
                    PreventClose = true,
                }
            );

        if (!dialog.Cancelled)
        {
            await LoadReleaseTemplateAsync();
        }
    }

    private async Task DeleteLinkCrypterTemplateAsync(
        UploadConfigLinkCrypterTemplateReadModel linkCrypter
    )
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteNamedItem", linkCrypter.LinkCrypterRegistrationName],
            L["DeleteLinkCrypterTemplateConfirmation", linkCrypter.LinkCrypterRegistrationName],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync(
            (UploadConfigLinkCrypterTemplateService service) =>
                service.DeleteAsync(linkCrypter.UploadConfigLinkCrypterTemplateId)
        );
        await LoadReleaseTemplateAsync();
    }
}
