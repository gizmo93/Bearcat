using System.Globalization;
using Bearcat.Domain.UseCases.ManageDistributionSites.ReadModels;
using Bearcat.Domain.UseCases.ManageDistributionSites.Repositories;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Localization;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Website.Pages.PostingActivity;

public partial class PostingActivityPage(
    IScopedOperationRunner operationRunner,
    NavigationManager navigationManager,
    TimeProvider timeProvider
) : ComponentBase
{
    private const string PostingActivityPath = "/posting-activity";
    private const int PageSize = 50;

    private IReadOnlyList<ForumPostingActivityReadModel> activities = [];
    private IReadOnlyList<DistributionSiteRegistrationReadModel> registrations = [];
    private IReadOnlyDictionary<ForumPostingActivityKind, int> todayCountsByKind =
        new Dictionary<ForumPostingActivityKind, int>();
    private ForumPostingActivitySearchQuery searchQuery = new(PageSize: PageSize);
    private ForumPostingActivitySearchQuery? loadedQuery;
    private DateTime today;
    private int totalCount;
    private bool isLoading = true;

    [SupplyParameterFromQuery(Name = "site")]
    public int? DistributionSiteRegistrationId { get; set; }

    [SupplyParameterFromQuery(Name = "kind")]
    public string? Kind { get; set; }

    [SupplyParameterFromQuery(Name = "q")]
    public string? SearchTerm { get; set; }

    [SupplyParameterFromQuery(Name = "page")]
    public int? Page { get; set; }

    private IReadOnlyList<SelectOption<int?>> DistributionSiteOptions =>
        registrations
            .OrderBy(registration => registration.Name, StringComparer.OrdinalIgnoreCase)
            .Select(registration => new SelectOption<int?>(
                registration.DistributionSiteRegistrationId,
                registration.Name
            ))
            .Prepend(new SelectOption<int?>(null, L["AllDistributionSites"]))
            .ToList();

    private IReadOnlyList<SelectOption<ForumPostingActivityKind?>> KindOptions =>
        Enum.GetValues<ForumPostingActivityKind>()
            .Select(kind => new SelectOption<ForumPostingActivityKind?>(kind, L.Localize(kind)))
            .Prepend(
                new SelectOption<ForumPostingActivityKind?>(null, L["AllPostingActivityKinds"])
            )
            .ToList();

    private IReadOnlyList<IGrouping<DateTime, ForumPostingActivityReadModel>> ActivitiesByDay =>
        activities.GroupBy(activity => activity.OccurredAt.Date).ToList();

    private int TodayPostedCount =>
        todayCountsByKind.GetValueOrDefault(ForumPostingActivityKind.Posted);

    private int TodayUpdatedCount =>
        todayCountsByKind.GetValueOrDefault(ForumPostingActivityKind.Updated);

    private int TodayFailedCount =>
        todayCountsByKind.GetValueOrDefault(ForumPostingActivityKind.PostFailed)
        + todayCountsByKind.GetValueOrDefault(ForumPostingActivityKind.UpdateFailed);

    private int CurrentPage => totalCount == 0 ? 1 : searchQuery.PageIndex + 1;
    private int TotalPages => Math.Max(1, (int)Math.Ceiling((double)totalCount / PageSize));
    private int FirstResult => totalCount == 0 ? 0 : searchQuery.PageIndex * PageSize + 1;
    private int LastResult => Math.Min(totalCount, (searchQuery.PageIndex + 1) * PageSize);

    protected override async Task OnInitializedAsync()
    {
        registrations = await operationRunner.RunAsync(
            (IDistributionSiteRegistrationReadRepository repository) => repository.GetAllAsync()
        );
    }

    protected override async Task OnParametersSetAsync()
    {
        var requestedQuery = new ForumPostingActivitySearchQuery(
            PageIndex: SearchUrlParameters.ParsePageIndex(Page),
            PageSize: PageSize,
            DistributionSiteRegistrationId: SearchUrlParameters.NullWhenZero(
                DistributionSiteRegistrationId
            ),
            Kind: SearchUrlParameters.ParseEnum<ForumPostingActivityKind>(Kind),
            EntityNameSearchTerm: SearchUrlParameters.NormalizeText(SearchTerm)
        );

        if (requestedQuery == loadedQuery)
        {
            return;
        }

        searchQuery = requestedQuery;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;

        try
        {
            today = timeProvider.GetLocalNow().Date;

            var (result, countsByKind) = await operationRunner.RunAsync(
                async (IForumPostingActivityRepository repository) =>
                {
                    var searchResult = await repository.SearchAsync(searchQuery);
                    var counts = await repository.GetCountsByKindAsync(today, today.AddDays(1));
                    return (searchResult, counts);
                }
            );

            activities = result.Items;
            totalCount = result.TotalCount;
            todayCountsByKind = countsByKind;
            searchQuery = searchQuery with { PageIndex = result.PageIndex };

            if (totalCount > 0 && searchQuery.PageIndex >= TotalPages)
            {
                searchQuery = searchQuery with { PageIndex = TotalPages - 1 };
                await LoadAsync();
                return;
            }

            loadedQuery = searchQuery;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void ApplyDistributionSite(int? distributionSiteRegistrationId)
    {
        NavigateToSearch(
            searchQuery with
            {
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
            },
            replaceHistoryEntry: false
        );
    }

    private void ApplyKind(ForumPostingActivityKind? kind)
    {
        NavigateToSearch(searchQuery with { Kind = kind }, replaceHistoryEntry: false);
    }

    private void ApplySearchTerm(string? searchTerm)
    {
        NavigateToSearch(
            searchQuery with
            {
                EntityNameSearchTerm = SearchUrlParameters.NormalizeText(searchTerm),
            },
            replaceHistoryEntry: true
        );
    }

    private void NavigateToSearch(ForumPostingActivitySearchQuery query, bool replaceHistoryEntry)
    {
        navigationManager.NavigateTo(BuildUrl(query, page: 1), replace: replaceHistoryEntry);
    }

    private string GetPageUrl(int page) => BuildUrl(searchQuery, page);

    private static string BuildUrl(ForumPostingActivitySearchQuery query, int page)
    {
        (string Key, string? Value)[] parameters =
        [
            ("site", query.DistributionSiteRegistrationId?.ToString(CultureInfo.InvariantCulture)),
            ("kind", query.Kind?.ToString()),
            ("q", SearchUrlParameters.NormalizeText(query.EntityNameSearchTerm)),
            ("page", page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null),
        ];

        var activeParameters = parameters
            .Where(parameter => parameter.Value is not null)
            .Select(parameter => KeyValuePair.Create(parameter.Key, parameter.Value));

        return QueryHelpers.AddQueryString(PostingActivityPath, activeParameters);
    }

    private string FormatDayHeading(DateTime day)
    {
        if (day == today)
        {
            return L["Today"];
        }

        return day == today.AddDays(-1)
            ? L["Yesterday"]
            : day.ToString("d", CultureInfo.CurrentCulture);
    }

    private static string? GetEntityUrl(ForumPostingActivityReadModel activity)
    {
        if (activity.ReleaseId is { } releaseId)
        {
            return $"/releases/{releaseId}";
        }

        return activity.ReleaseCollectionId is { } releaseCollectionId
            ? $"/release-collections/{releaseCollectionId}"
            : null;
    }

    private static BadgeVariant GetKindVariant(ForumPostingActivityKind kind)
    {
        return kind switch
        {
            ForumPostingActivityKind.PostFailed => BadgeVariant.Destructive,
            ForumPostingActivityKind.UpdateFailed => BadgeVariant.Destructive,
            ForumPostingActivityKind.ThreadSelectionNeeded => BadgeVariant.Outline,
            _ => BadgeVariant.Secondary,
        };
    }

    private static string GetKindIcon(ForumPostingActivityKind kind)
    {
        return kind switch
        {
            ForumPostingActivityKind.Posted => "send",
            ForumPostingActivityKind.Updated => "file-pen",
            ForumPostingActivityKind.PostFailed => "circle-x",
            ForumPostingActivityKind.UpdateFailed => "circle-x",
            ForumPostingActivityKind.ThreadSelectionNeeded => "messages-square",
            ForumPostingActivityKind.LocationAddedManually => "link",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    private static string GetTriggerIcon(ForumPostingActivityTrigger trigger)
    {
        return trigger switch
        {
            ForumPostingActivityTrigger.BackgroundTask => "bot",
            ForumPostingActivityTrigger.User => "user",
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, null),
        };
    }
}
