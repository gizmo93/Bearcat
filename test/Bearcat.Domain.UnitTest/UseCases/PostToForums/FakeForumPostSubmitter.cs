using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Shared.ForumPosting;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public sealed class FakeForumPostSubmitter : IForumPostSubmitter
{
    private readonly Lock stateLock = new();

    private readonly Dictionary<int, TaskCompletionSource> submitStartedByRegistrationId = [];

    private readonly Dictionary<int, int> runningSubmitCountsByRegistrationId = [];

    public List<ExistingThread> ExistingThreads { get; init; } = [];

    public string NewThreadUrl { get; init; } = "https://forum.test/threads/new";

    public string NewPostUrl { get; init; } = "https://blog.test/?p=1";

    public string ReplyUrl { get; init; } = "https://forum.test/threads/existing#post-2";

    public Exception? ThrowOnSubmit { get; init; }

    public HashSet<int> FailingRegistrationIds { get; init; } = [];

    public TimeSpan SubmitDuration { get; init; } = TimeSpan.Zero;

    public Dictionary<int, int> RegistrationIdsToAwaitBeforeCompletingSubmit { get; init; } = [];

    public TimeSpan AwaitedSubmitTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public Dictionary<int, int> MaximumConcurrentSubmitCountsByRegistrationId { get; } = [];

    public List<SubmittedNewThread> NewThreads { get; } = [];

    public List<SubmittedNewPost> NewPosts { get; } = [];

    public List<SubmittedReply> Replies { get; } = [];

    public List<EditedPost> EditedPosts { get; } = [];

    public string EditedPostUrl { get; init; } = "https://forum.test/threads/existing/post-2";

    public List<string> SearchedReleaseNames { get; } = [];

    public List<ExistingBlogPost> ExistingBlogPosts { get; init; } = [];

    public List<string> SearchedBlogPostTitles { get; } = [];

    public List<PublishedExistingPost> PublishedExistingPosts { get; } = [];

    public Task<IReadOnlyList<ExistingThread>> FindExistingThreadsAsync(
        int registrationId,
        string targetNodeId,
        string releaseName,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            SearchedReleaseNames.Add(releaseName);
        }

        return Task.FromResult<IReadOnlyList<ExistingThread>>(ExistingThreads);
    }

    public Dictionary<string, string> OwnPostUrlsByThreadUrl { get; init; } = [];

    public List<string> ThreadUrlsCheckedForOwnPost { get; } = [];

    public Task<string?> FindPostOfLoggedInUserAsync(
        int registrationId,
        IReadOnlyList<string> threadUrls,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            ThreadUrlsCheckedForOwnPost.AddRange(threadUrls);
        }

        var ownPostUrl = threadUrls
            .Select(threadUrl => OwnPostUrlsByThreadUrl.GetValueOrDefault(threadUrl))
            .FirstOrDefault(postUrl => postUrl is not null);

        return Task.FromResult(ownPostUrl);
    }

    public async Task<SubmittedPost> SubmitNewThreadAsync(
        int registrationId,
        string targetNodeId,
        string title,
        IReadOnlyList<string> prefixIds,
        string body,
        CancellationToken cancellationToken = default
    )
    {
        await RunSubmitAsync(registrationId, () =>
            NewThreads.Add(
                new SubmittedNewThread(registrationId, targetNodeId, title, prefixIds, body)
            )
        );

        return new SubmittedPost(NewThreadUrl);
    }

    public async Task<SubmittedPost> SubmitNewPostAsync(
        int registrationId,
        string targetNodeId,
        string title,
        string body,
        string? coverImageUrl,
        CancellationToken cancellationToken = default
    )
    {
        await RunSubmitAsync(registrationId, () =>
            NewPosts.Add(new SubmittedNewPost(registrationId, targetNodeId, title, body))
        );

        return new SubmittedPost(NewPostUrl);
    }

    public Task<IReadOnlyList<ExistingBlogPost>> FindExistingPostsAsync(
        int registrationId,
        string title,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            SearchedBlogPostTitles.Add(title);
        }

        return Task.FromResult<IReadOnlyList<ExistingBlogPost>>(ExistingBlogPosts);
    }

    public async Task<SubmittedPost> PublishExistingPostAsync(
        int registrationId,
        string postedUrl,
        string body,
        CancellationToken cancellationToken = default
    )
    {
        await RunSubmitAsync(registrationId, () =>
            PublishedExistingPosts.Add(new PublishedExistingPost(registrationId, postedUrl, body))
        );

        return new SubmittedPost(postedUrl);
    }

    public async Task<SubmittedPost> SubmitReplyAsync(
        int registrationId,
        string threadUrl,
        string body,
        CancellationToken cancellationToken = default
    )
    {
        await RunSubmitAsync(registrationId, () =>
            Replies.Add(new SubmittedReply(registrationId, threadUrl, body))
        );

        return new SubmittedPost(ReplyUrl);
    }

    public async Task<SubmittedPost> EditPostAsync(
        int registrationId,
        string postedUrl,
        string body,
        CancellationToken cancellationToken = default
    )
    {
        await RunSubmitAsync(registrationId, () =>
            EditedPosts.Add(new EditedPost(registrationId, postedUrl, body))
        );

        return new SubmittedPost(EditedPostUrl);
    }

    private async Task RunSubmitAsync(int registrationId, Action recordSubmit)
    {
        FailWhenRequested(registrationId);

        StartSubmit(registrationId);

        try
        {
            if (SubmitDuration > TimeSpan.Zero)
            {
                await Task.Delay(SubmitDuration);
            }

            if (
                RegistrationIdsToAwaitBeforeCompletingSubmit.TryGetValue(
                    registrationId,
                    out var awaitedRegistrationId
                )
            )
            {
                await GetSubmitStarted(awaitedRegistrationId).Task.WaitAsync(AwaitedSubmitTimeout);
            }

            lock (stateLock)
            {
                recordSubmit();
            }
        }
        finally
        {
            lock (stateLock)
            {
                runningSubmitCountsByRegistrationId[registrationId]--;
            }
        }
    }

    private void StartSubmit(int registrationId)
    {
        lock (stateLock)
        {
            var runningSubmitCount =
                runningSubmitCountsByRegistrationId.GetValueOrDefault(registrationId) + 1;

            runningSubmitCountsByRegistrationId[registrationId] = runningSubmitCount;

            MaximumConcurrentSubmitCountsByRegistrationId[registrationId] = Math.Max(
                MaximumConcurrentSubmitCountsByRegistrationId.GetValueOrDefault(registrationId),
                runningSubmitCount
            );
        }

        GetSubmitStarted(registrationId).TrySetResult();
    }

    private TaskCompletionSource GetSubmitStarted(int registrationId)
    {
        lock (stateLock)
        {
            if (!submitStartedByRegistrationId.TryGetValue(registrationId, out var submitStarted))
            {
                submitStarted = new TaskCompletionSource(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                submitStartedByRegistrationId[registrationId] = submitStarted;
            }

            return submitStarted;
        }
    }

    private void FailWhenRequested(int registrationId)
    {
        if (ThrowOnSubmit is not null)
        {
            throw ThrowOnSubmit;
        }

        if (FailingRegistrationIds.Contains(registrationId))
        {
            throw new InvalidOperationException($"Submit to {registrationId} failed");
        }
    }
}
