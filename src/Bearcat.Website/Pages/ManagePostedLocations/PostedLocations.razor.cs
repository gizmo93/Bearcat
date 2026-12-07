using Bearcat.Domain.UseCases.ManageDistributionSites;
using Bearcat.Domain.UseCases.ManageDistributionSites.ReadModels;
using Bearcat.Domain.UseCases.ManageDistributionSites.Repositories;
using Bearcat.Domain.UseCases.ManagePostedLocations;
using Bearcat.Domain.UseCases.ManagePostedLocations.ReadModels;
using Bearcat.Domain.UseCases.ManagePostedLocations.Repositories;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.PostUpdate;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Bearcat.Website.Pages.ManagePostedLocations;

public partial class PostedLocations(
    IScopedOperationRunner operationRunner,
    DialogService dialogService,
    ToastService toastService
) : ComponentBase, IReloadableComponent
{
    [Parameter]
    public int? ReleaseId { get; set; }

    [Parameter]
    public int? ReleaseCollectionId { get; set; }

    [Parameter]
    public EventCallback OnLocationsChanged { get; set; }

    private const int NoDistributionSiteValue = 0;

    private IReadOnlyList<PostedLocationReadModel> locations = [];
    private IReadOnlyList<DistributionSiteRegistrationReadModel> registrations = [];
    private IReadOnlyDictionary<int, string> baseUrlsByRegistrationId =
        new Dictionary<int, string>();
    private int selectedRegistrationId = NoDistributionSiteValue;
    private string? newUrl;
    private BbInput? urlInput;
    private bool isAdding;
    private bool isUrlInputFocusRequested;
    private bool isBusy;
    private string? errorMessage;

    protected override async Task OnInitializedAsync()
    {
        await ReloadAsync();
    }

    public async Task ReloadAsync()
    {
        locations = await operationRunner.RunAsync(
            (IPostedLocationReadRepository repository) =>
                ReleaseCollectionId is { } collectionId
                    ? repository.GetForCollectionAsync(collectionId)
                    : repository.GetForReleaseAsync(ReleaseId!.Value)
        );

        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!isUrlInputFocusRequested || urlInput is null)
        {
            return;
        }

        isUrlInputFocusRequested = false;
        await urlInput.FocusAsync();
    }

    private IReadOnlyList<SelectOption<int>> RegistrationOptions =>
        registrations
            .Select(registration => new SelectOption<int>(
                registration.DistributionSiteRegistrationId,
                registration.Name
            ))
            .Prepend(new SelectOption<int>(NoDistributionSiteValue, L["NoDistributionSite"]))
            .ToList();

    private async Task StartAddingAsync()
    {
        isAdding = true;
        isUrlInputFocusRequested = true;
        errorMessage = null;
        selectedRegistrationId = NoDistributionSiteValue;

        var allRegistrations = await operationRunner.RunAsync(
            (IDistributionSiteRegistrationReadRepository repository) => repository.GetAllAsync()
        );
        registrations = allRegistrations
            .Where(registration => registration.IsActive)
            .OrderBy(registration => registration.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var registrationIds = registrations
            .Select(registration => registration.DistributionSiteRegistrationId)
            .ToList();

        baseUrlsByRegistrationId = await operationRunner.RunAsync(
            (DistributionSiteRegistrationService service) =>
                service.GetBaseUrlsByRegistrationIdAsync(registrationIds)
        );
    }

    private void CancelAdding()
    {
        isAdding = false;
        newUrl = null;
        selectedRegistrationId = NoDistributionSiteValue;
    }

    private void SelectRegistrationMatchingUrl()
    {
        var urlHost = newUrl is null ? null : UrlHost.GetHostWithoutWwwPrefix(newUrl);

        if (urlHost is null)
        {
            return;
        }

        var matchingRegistrationId = baseUrlsByRegistrationId
            .Where(entry =>
                string.Equals(
                    UrlHost.GetHostWithoutWwwPrefix(entry.Value),
                    urlHost,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            .Select(entry => (int?)entry.Key)
            .FirstOrDefault();

        if (matchingRegistrationId is { } registrationId)
        {
            selectedRegistrationId = registrationId;
        }
    }

    private void HandleAddFormKeyDown(KeyboardEventArgs eventArgs)
    {
        if (eventArgs.Key == "Escape")
        {
            CancelAdding();
        }
    }

    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(newUrl))
        {
            return;
        }

        var url = newUrl;
        int? distributionSiteRegistrationId =
            selectedRegistrationId == NoDistributionSiteValue ? null : selectedRegistrationId;

        await RunBusyAsync(async () =>
        {
            await operationRunner.RunAsync<PostedLocationService>(async service =>
            {
                if (ReleaseCollectionId is { } collectionId)
                {
                    await service.AddForCollectionAsync(
                        releaseCollectionId: collectionId,
                        url: url,
                        distributionSiteRegistrationId: distributionSiteRegistrationId
                    );
                    return;
                }

                await service.AddForReleaseAsync(
                    releaseId: ReleaseId!.Value,
                    url: url,
                    distributionSiteRegistrationId: distributionSiteRegistrationId
                );
            });

            newUrl = null;
            isAdding = false;
            selectedRegistrationId = NoDistributionSiteValue;
            await ReloadAsync();
            await OnLocationsChanged.InvokeAsync();
        });
    }

    private async Task UpdateAsync(PostedLocationReadModel location)
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(UpdatePostedLocationDialog.PostedUrl)] = location.Url,
            [nameof(UpdatePostedLocationDialog.DistributionSiteRegistrationId)] =
                location.DistributionSiteRegistrationId,
            [nameof(UpdatePostedLocationDialog.ForumPostTemplateId)] = location.ForumPostTemplateId,
            [nameof(UpdatePostedLocationDialog.TemplateType)] = ReleaseCollectionId is null
                ? ForumPostTemplateType.Release
                : ForumPostTemplateType.ReleaseCollection,
        };

        var dialog = await dialogService.OpenAsync<UpdatePostedLocationDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["UpdatePostedLocationTitle"],
                Description = L["UpdatePostedLocationDescription"],
                ShowClose = true,
            }
        );

        if (dialog.Cancelled)
        {
            return;
        }

        var forumPostTemplateId = dialog.GetData<int>();

        await RunBusyAsync(async () =>
        {
            var result = await operationRunner.RunAsync(
                (AutoForumPostUpdateService service) =>
                    service.UpdatePostedLocationAsync(
                        location.PostedLocationId,
                        forumPostTemplateId
                    )
            );

            if (result.Status != AutoPostResultStatus.Updated)
            {
                errorMessage = string.Join(" ", result.Errors);
                return;
            }

            toastService.Success(L["UpdatePostedLocationSucceeded"]);
            await ReloadAsync();
            await OnLocationsChanged.InvokeAsync();
        });
    }

    private async Task DeleteAsync(int postedLocationId)
    {
        await RunBusyAsync(async () =>
        {
            await operationRunner.RunAsync(
                (PostedLocationService service) => service.DeleteAsync(postedLocationId)
            );
            await ReloadAsync();
            await OnLocationsChanged.InvokeAsync();
        });
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        isBusy = true;
        errorMessage = null;

        try
        {
            await action();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isBusy = false;
        }
    }
}
