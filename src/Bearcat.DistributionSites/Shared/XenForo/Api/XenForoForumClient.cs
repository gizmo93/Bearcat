using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Abstractions.DistributionSite.Results;

namespace Bearcat.DistributionSites.Shared.XenForo.Api;

public sealed partial class XenForoForumClient : IDisposable
{
    public const string HttpClientName = "XenForo";

    private const int MaximumThreadPagesToSearchForOwnPost = 50;

    private const string LoginCaptchaSelector =
        "[data-xf-init*='captcha'], [data-xf-init*='turnstile'], .g-recaptcha, .h-captcha, .cf-turnstile";

    private const string CloudflareChallengeErrorMessage =
        "The forum answered with a Cloudflare challenge, which Bearcat cannot solve.";

    private readonly Uri baseUri;
    private readonly DistributionSession session;
    private readonly HttpClient http;
    private readonly HtmlParser parser = new();
    private readonly CookieContainer cookies = new();

    public XenForoForumClient(
        IHttpClientFactory httpClientFactory,
        Uri baseUri,
        DistributionSession session
    )
    {
        this.baseUri = baseUri;
        this.session = session;

        http = httpClientFactory.CreateClient(HttpClientName);
        http.BaseAddress = baseUri;
        http.DefaultRequestHeaders.UserAgent.ParseAdd(session.UserAgent);
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de-DE,de;q=0.9");
        http.DefaultRequestHeaders.Accept.ParseAdd(
            "text/html,application/xhtml+xml,application/xml;q=0.9"
        );

        foreach (var cookie in session.Cookies)
        {
            cookies.Add(
                new Cookie(
                    name: cookie.Name,
                    value: cookie.Value,
                    path: cookie.Path,
                    domain: cookie.Domain
                )
            );
        }
    }

    public async Task<bool> IsLoggedInAsync(CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync("", cancellationToken);
        return IsLoggedIn(document);
    }

    public async Task<DistributionSiteLoginResult> LogInAsync(
        string username,
        string password,
        CancellationToken cancellationToken
    )
    {
        var homePage = await DownloadPageForLoginAsync(baseUri, cancellationToken);
        if (homePage.ErrorMessage is not null)
        {
            return CreateLoginFailure(homePage.ErrorMessage);
        }

        var loginPageUrl = baseUri;
        var loginForm = FindLoginForm(homePage.Document);

        if (loginForm is null || !HasCsrfToken(loginForm))
        {
            loginPageUrl = ReadLoginPageUrl(homePage.Document);

            var loginPage = await DownloadPageForLoginAsync(loginPageUrl, cancellationToken);
            if (loginPage.ErrorMessage is not null)
            {
                return CreateLoginFailure(loginPage.ErrorMessage);
            }

            loginForm = FindLoginForm(loginPage.Document);
        }

        if (loginForm is null)
        {
            return CreateLoginFailure($"Could not locate the login form at {loginPageUrl}.");
        }

        if (LoginFormRequiresCaptcha(loginForm))
        {
            return CreateLoginFailure(
                "The forum requires a captcha for login, which Bearcat cannot solve."
            );
        }

        List<KeyValuePair<string, string>> credentials =
        [
            new("login", username),
            new("password", password),
            new("remember", "1"),
        ];
        var fields = CollectFormFields(loginForm, credentials);
        fields.AddRange(credentials);

        using var loginRequest = new HttpRequestMessage(
            HttpMethod.Post,
            GetFormActionUrl(loginForm, loginPageUrl)
        )
        {
            Content = new FormUrlEncodedContent(fields),
        };
        loginRequest.Headers.Referrer = loginPageUrl;

        using var loginResponse = await SendAsync(loginRequest, cancellationToken);
        return await ReadLoginResultAsync(loginResponse, cancellationToken);
    }

    private async Task<DownloadedPage> DownloadPageForLoginAsync(
        Uri pageUrl,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, pageUrl);
        using var response = await SendAsync(request, cancellationToken);
        var document = await ParseResponseDocumentAsync(response, cancellationToken);

        if (IsCloudflareChallenge(response, document))
        {
            return new DownloadedPage(document, CloudflareChallengeErrorMessage);
        }

        return response.IsSuccessStatusCode
            ? new DownloadedPage(document, ErrorMessage: null)
            : new DownloadedPage(
                document,
                $"The forum page {pageUrl} returned HTTP {(int)response.StatusCode}."
            );
    }

    private Uri ReadLoginPageUrl(IDocument document)
    {
        var loginLinkHref = (
            document.QuerySelector("a.p-navgroup-link--logIn")
            ?? document.QuerySelector(".p-navgroup--guest a[href*='login']")
        )?.GetAttribute("href");

        return string.IsNullOrWhiteSpace(loginLinkHref)
            ? new Uri(baseUri, "login/")
            : new Uri(baseUri, loginLinkHref);
    }

    private async Task<DistributionSiteLoginResult> ReadLoginResultAsync(
        HttpResponseMessage loginResponse,
        CancellationToken cancellationToken
    )
    {
        var document = await ParseResponseDocumentAsync(loginResponse, cancellationToken);

        if (IsTwoStepVerificationPage(loginResponse.RequestMessage!.RequestUri!, document))
        {
            return CreateLoginFailure(
                "The forum requires two-step verification for this account, which Bearcat cannot complete."
            );
        }

        if (IsCloudflareChallenge(loginResponse, document))
        {
            return CreateLoginFailure(CloudflareChallengeErrorMessage);
        }

        if (IsLoggedIn(document))
        {
            return new DistributionSiteLoginResult(
                Session: CreateSessionFromCookies(),
                ErrorMessage: null
            );
        }

        return CreateLoginFailure(
            ReadLoginErrorMessage(loginResponse, document) ?? "Login was rejected by the forum."
        );
    }

    private static IElement? FindLoginForm(IDocument document)
    {
        return document
            .QuerySelectorAll("form")
            .FirstOrDefault(form =>
                form.QuerySelector("input[name='login']") is not null
                && form.QuerySelector("input[name='password']") is not null
            );
    }

    private static bool HasCsrfToken(IElement form)
    {
        return !string.IsNullOrWhiteSpace(
            form.QuerySelector("input[name='_xfToken']")?.GetAttribute("value")
        );
    }

    private static bool IsTwoStepVerificationPage(Uri pageUrl, IDocument document)
    {
        if (pageUrl.AbsoluteUri.Contains("login/two-step", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return document
            .QuerySelectorAll("form")
            .Any(form =>
                form.GetAttribute("action")
                    ?.Contains("two-step", StringComparison.OrdinalIgnoreCase) == true
                && form.QuerySelector("input[name='code']") is not null
            );
    }

    private static bool LoginFormRequiresCaptcha(IElement loginForm)
    {
        return loginForm.QuerySelector(LoginCaptchaSelector) is not null;
    }

    private static bool IsCloudflareChallenge(HttpResponseMessage response, IDocument document)
    {
        if (
            response.Headers.TryGetValues("cf-mitigated", out var mitigations)
            && mitigations.Contains("challenge", StringComparer.OrdinalIgnoreCase)
        )
        {
            return true;
        }

        return response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.ServiceUnavailable
            && document.Title?.Contains("Just a moment", StringComparison.OrdinalIgnoreCase)
                == true;
    }

    private string? ReadLoginErrorMessage(HttpResponseMessage loginResponse, IDocument document)
    {
        var errorBlock = document.QuerySelector(".blockMessage--error")
            ?? (
                loginResponse.IsSuccessStatusCode
                    ? null
                    : document.QuerySelector(
                        ".blockMessage:not(.u-noJsOnly):not(.js-browserWarning)"
                    )
            );

        if (errorBlock is null)
        {
            return null;
        }

        var errorText = StripHtml(errorBlock.InnerHtml);
        return errorText.Length > 0 ? errorText : null;
    }

    private DistributionSession CreateSessionFromCookies()
    {
        var sessionCookies = cookies
            .GetAllCookies()
            .Where(cookie => !cookie.Expired)
            .Select(cookie => new SessionCookie(
                Name: cookie.Name,
                Value: cookie.Value,
                Domain: cookie.Domain,
                Path: cookie.Path
            ))
            .ToList();

        return session with
        {
            Cookies = sessionCookies,
        };
    }

    private static DistributionSiteLoginResult CreateLoginFailure(string errorMessage)
    {
        return new DistributionSiteLoginResult(Session: null, ErrorMessage: errorMessage);
    }

    private static bool IsLoggedIn(IDocument document)
    {
        var loggedIn = document.QuerySelector("html")?.GetAttribute("data-logged-in");
        return string.Equals(loggedIn, "true", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<ForumTargetNode>> GetForumTreeAsync(
        CancellationToken cancellationToken
    )
    {
        var document = await GetDocumentAsync("", cancellationToken);

        var roots = new List<NodeBuilder>();
        var categoryBlocks = new Dictionary<IElement, NodeBuilder>();

        foreach (var card in document.QuerySelectorAll(".node--category, .node--forum"))
        {
            var node = new NodeBuilder(
                ReadForumTargetId(card),
                ReadNodeTitle(card),
                canReceivePosts: card.ClassList.Contains("node--forum")
            );
            node.Children.AddRange(ReadSubforums(card));

            var block = card.Closest(".block--category");
            if (block is null)
            {
                roots.Add(node);
                continue;
            }

            if (!categoryBlocks.TryGetValue(block, out var category))
            {
                category = ReadCategoryBlock(block);
                categoryBlocks.Add(block, category);
                roots.Add(category);
            }

            category.Children.Add(node);
        }

        return roots.Select(builder => builder.Build()).ToList();
    }

    private NodeBuilder ReadCategoryBlock(IElement block)
    {
        var headerLink = block.QuerySelector(".block-header a");
        var href = headerLink?.GetAttribute("href");
        var id = string.IsNullOrWhiteSpace(href)
            ? block.QuerySelector(".u-anchorTarget")?.Id ?? block.ClassName ?? string.Empty
            : new Uri(baseUri, href).ToString();
        var title = (headerLink ?? block.QuerySelector(".block-header"))?.TextContent.Trim();

        return new NodeBuilder(
            new ForumTargetId(id),
            title ?? string.Empty,
            canReceivePosts: false
        );
    }

    public async Task<IReadOnlyList<ExistingThread>> SearchThreadsAsync(
        string keywords,
        string? forumUrl,
        CancellationToken cancellationToken
    )
    {
        var searchPageUrl = new Uri(baseUri, "search/");

        var token = GetCsrfToken(
            await GetDocumentAsync(searchPageUrl.ToString(), cancellationToken)
        );

        var form = new List<KeyValuePair<string, string>>
        {
            new("keywords", keywords),
            new("search_type", "post"),
            new("c[title_only]", "1"),
            new("order", "relevance"),
            new("grouped", "1"),
            new("_xfToken", token),
            new("_xfResponseType", "json"),
            new("_xfWithData", "1"),
            new("_xfRequestUri", searchPageUrl.AbsolutePath),
        };

        if (ExtractNodeId(forumUrl) is { } nodeId)
        {
            form.Add(
                new KeyValuePair<string, string>(
                    "c[nodes][0]",
                    nodeId.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(baseUri, "search/search")
        )
        {
            Content = new FormUrlEncodedContent(form),
        };

        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var response = await SendAsync(request, cancellationToken);

        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var resultsPageUrl = ReadSearchResultsUrlFromJsonResponse(body);

        if (resultsPageUrl is null)
        {
            return [];
        }

        var document = await GetDocumentAsync(resultsPageUrl, cancellationToken);

        var results = new List<ExistingThread>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var link in document.QuerySelectorAll(".contentRow-title a"))
        {
            var href = link.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href))
            {
                continue;
            }

            var absolute = new Uri(baseUri, href).ToString();

            if (seen.Add(absolute))
            {
                results.Add(new ExistingThread(ReadThreadTitleWithoutPrefixLabels(link), absolute));
            }
        }

        return results;
    }

    private string? ReadSearchResultsUrlFromJsonResponse(string body)
    {
        using var json = ParseJson(body);
        var root = json.RootElement;

        if (root.ValueKind is not JsonValueKind.Object)
        {
            throw new InvalidOperationException(CreateUnexpectedSearchResponseMessage(body));
        }

        var status = ReadString(root, "status");

        if (string.Equals(status, "error", StringComparison.OrdinalIgnoreCase))
        {
            var errors = ReadErrorMessages(root);

            throw new InvalidOperationException(
                errors.Count > 0
                    ? $"XenForo rejected the thread search: {string.Join(" | ", errors)}"
                    : CreateUnexpectedSearchResponseMessage(body)
            );
        }

        if (!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(CreateUnexpectedSearchResponseMessage(body));
        }

        var redirect = ReadString(root, "redirect");

        return string.IsNullOrWhiteSpace(redirect) ? null : new Uri(baseUri, redirect).ToString();
    }

    private static string CreateUnexpectedSearchResponseMessage(string body)
    {
        return $"Unexpected XenForo response to the thread search: {body[..Math.Min(body.Length, 200)]}";
    }

    private static string ReadThreadTitleWithoutPrefixLabels(IElement link)
    {
        var linkCopy = (IElement)link.Clone();

        foreach (var label in linkCopy.QuerySelectorAll(".label, .label-append").ToList())
        {
            label.Remove();
        }

        return linkCopy.TextContent.Trim();
    }

    public async Task<IReadOnlyList<ThreadPrefix>> GetThreadPrefixesAsync(
        string forumUrl,
        CancellationToken cancellationToken
    )
    {
        var formUrl = new Uri(CreateUriWithTrailingSlash(forumUrl), "post-thread");
        var document = await GetDocumentAsync(formUrl.ToString(), cancellationToken);

        var select = document.QuerySelector("select[name='prefix_id[]']")
            ?? document.QuerySelector("select[name='prefix_id']");

        if (select is null)
        {
            return [];
        }

        return select
            .QuerySelectorAll("option")
            .Select(option => new ThreadPrefix(
                option.GetAttribute("value") ?? string.Empty,
                option.TextContent.Trim()
            ))
            .Where(prefix => prefix.Id is not ("" or "0"))
            .ToList();
    }

    public async Task<PreparedDraft> PrepareNewThreadDraftAsync(
        string forumUrl,
        string title,
        IReadOnlyList<string> prefixIds,
        string body,
        CancellationToken cancellationToken
    )
    {
        var formUrl = new Uri(CreateUriWithTrailingSlash(forumUrl), "post-thread");
        var (token, draftUrl) = await GetCsrfTokenAndDraftUrlAsync(formUrl, cancellationToken);

        var fields = new List<KeyValuePair<string, string>>
        {
            new("title", title),
            new("message", body),
        };
        fields.AddRange(
            prefixIds.Select(prefixId => new KeyValuePair<string, string>("prefix_id[]", prefixId))
        );

        await SaveDraftAsync(
            draftUrl: draftUrl,
            fields: fields,
            token: token,
            cancellationToken: cancellationToken
        );

        return new PreparedDraft(
            DraftEditorUrl: formUrl.ToString(),
            RequiresSameAccountBrowserSession: true,
            PostUrl: null
        );
    }

    public async Task<PreparedDraft> PrepareReplyDraftAsync(
        string threadUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        var thread = CreateUriWithTrailingSlash(threadUrl);
        var (token, draftUrl) = await GetCsrfTokenAndDraftUrlAsync(thread, cancellationToken);

        await SaveDraftAsync(
            draftUrl: draftUrl,
            fields: new Dictionary<string, string> { ["message"] = body },
            token: token,
            cancellationToken: cancellationToken
        );

        return new PreparedDraft(
            DraftEditorUrl: thread.ToString(),
            RequiresSameAccountBrowserSession: true,
            PostUrl: null
        );
    }

    public async Task<SubmittedPost> SubmitNewThreadAsync(
        string forumUrl,
        string title,
        IReadOnlyList<string> prefixIds,
        string message,
        CancellationToken cancellationToken
    )
    {
        var fieldValuesToSubmit = new List<KeyValuePair<string, string>>
        {
            new("title", title),
            new("message", message),
        };
        fieldValuesToSubmit.AddRange(
            prefixIds.Select(prefixId => new KeyValuePair<string, string>("prefix_id[]", prefixId))
        );

        return await SubmitFormAsync(
            pageUrl: new Uri(CreateUriWithTrailingSlash(forumUrl), "post-thread"),
            textInFormActionUrl: "post-thread",
            fieldValuesToSubmit: fieldValuesToSubmit,
            cancellationToken: cancellationToken
        );
    }

    public async Task<SubmittedPost> SubmitReplyAsync(
        string threadUrl,
        string message,
        CancellationToken cancellationToken
    )
    {
        return await SubmitFormAsync(
            pageUrl: CreateUriWithTrailingSlash(threadUrl),
            textInFormActionUrl: "add-reply",
            fieldValuesToSubmit: [new KeyValuePair<string, string>("message", message)],
            cancellationToken: cancellationToken
        );
    }

    public async Task<SubmittedPost> EditPostAsync(
        string postedUrl,
        string message,
        bool removeExistingAttachments,
        CancellationToken cancellationToken
    )
    {
        var postId = await GetPostIdFromUrlOrPageAsync(postedUrl, cancellationToken);
        var editPath = $"posts/{postId}/edit";

        if (removeExistingAttachments)
        {
            await DeleteAttachmentsOfPostAsync(editPath, cancellationToken);
        }

        return await SubmitFormAsync(
            pageUrl: new Uri(baseUri, editPath),
            textInFormActionUrl: editPath,
            fieldValuesToSubmit: [new KeyValuePair<string, string>("message", message)],
            cancellationToken: cancellationToken,
            keepExistingFieldValues: true
        );
    }

    private async Task DeleteAttachmentsOfPostAsync(
        string editPath,
        CancellationToken cancellationToken
    )
    {
        var document = await GetDocumentAsync(editPath, cancellationToken);

        var form = FindForm(document, editPath)
            ?? throw new InvalidOperationException(
                $"Could not locate the '{editPath}' form to remove its attachments."
            );

        var attachmentIds = form.QuerySelectorAll(".js-attachmentFile[data-attachment-id]")
            .Select(file => file.GetAttribute("data-attachment-id")!)
            .ToList();

        if (attachmentIds.Count == 0)
        {
            return;
        }

        var manageHref = form.QuerySelector(".js-attachmentUpload")?.GetAttribute("href")
            ?? throw new InvalidOperationException(
                $"Could not locate the attachment manage URL in the '{editPath}' form."
            );

        var manageUrl = new Uri(baseUri, manageHref);
        var token = GetCsrfToken(document);

        foreach (var attachmentId in attachmentIds)
        {
            await DeleteAttachmentAsync(
                manageUrl: manageUrl,
                attachmentId: attachmentId,
                token: token,
                cancellationToken: cancellationToken
            );
        }
    }

    private async Task DeleteAttachmentAsync(
        Uri manageUrl,
        string attachmentId,
        string token,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, manageUrl)
        {
            Content = new FormUrlEncodedContent([
                new KeyValuePair<string, string>("delete", attachmentId),
                new KeyValuePair<string, string>("_xfToken", token),
                new KeyValuePair<string, string>("_xfResponseType", "json"),
            ]),
        };

        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var json = ParseJson(body);

        if (
            json.RootElement.ValueKind is not JsonValueKind.Object
            || !json.RootElement.TryGetProperty("delete", out _)
        )
        {
            throw new InvalidOperationException(
                $"XenForo did not delete attachment {attachmentId}: {body[..Math.Min(body.Length, 200)]}"
            );
        }
    }

    private async Task<string> GetPostIdFromUrlOrPageAsync(
        string postedUrl,
        CancellationToken cancellationToken
    )
    {
        if (ExtractPostId(postedUrl) is { } knownPostId)
        {
            return knownPostId;
        }

        var username = await GetLoggedInUsernameAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "Could not determine the logged in XenForo user."
            );

        var document = await GetDocumentAsync(postedUrl, cancellationToken);

        var postUrl = GetPostUrl(FindFirstPostOfUser(document, username))
            ?? throw new InvalidOperationException(
                $"Could not locate a post of '{username}' at {postedUrl}."
            );

        return ExtractPostId(postUrl)
            ?? throw new InvalidOperationException(
                $"Could not determine the post id of {postUrl}."
            );
    }

    public async Task<string?> GetLoggedInUsernameAsync(CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync("", cancellationToken);
        var username = document
            .QuerySelector(".p-navgroup-link--user .p-navgroup-linkText")
            ?.TextContent.Trim();

        return string.IsNullOrWhiteSpace(username) ? null : username;
    }

    public async Task<string?> FindLatestPostUrlInThreadAsync(
        string threadUrl,
        string username,
        CancellationToken cancellationToken
    )
    {
        var document = await GetDocumentAsync(threadUrl, cancellationToken);

        var lastPage = GetLastPageNumber(document);
        if (lastPage > 1)
        {
            var pageUrl = new Uri(CreateUriWithTrailingSlash(threadUrl), $"page-{lastPage}");
            document = await GetDocumentAsync(pageUrl.ToString(), cancellationToken);
        }

        return GetPostUrl(FindLastPostOfUser(document, username));
    }

    public async Task<string?> FindPostOfUserInThreadAsync(
        string threadUrl,
        string username,
        CancellationToken cancellationToken
    )
    {
        var firstPage = await GetDocumentAsync(threadUrl, cancellationToken);
        var postUrlOnFirstPage = GetPostUrl(FindFirstPostOfUser(firstPage, username));

        if (postUrlOnFirstPage is not null)
        {
            return postUrlOnFirstPage;
        }

        var lastPageNumber = GetLastPageNumber(firstPage);

        if (lastPageNumber > MaximumThreadPagesToSearchForOwnPost)
        {
            throw new InvalidOperationException(
                $"The thread {threadUrl} has {lastPageNumber} pages. Bearcat checks at most {MaximumThreadPagesToSearchForOwnPost} pages for an own post and does not post without that check."
            );
        }

        for (var pageNumber = 2; pageNumber <= lastPageNumber; pageNumber++)
        {
            var pageUrl = new Uri(CreateUriWithTrailingSlash(threadUrl), $"page-{pageNumber}");
            var page = await GetDocumentAsync(pageUrl.ToString(), cancellationToken);
            var postUrl = GetPostUrl(FindFirstPostOfUser(page, username));

            if (postUrl is not null)
            {
                return postUrl;
            }
        }

        return null;
    }

    public async Task<string?> FindNewThreadPostUrlAsync(
        string? forumUrl,
        string title,
        string username,
        CancellationToken cancellationToken
    )
    {
        var threadUrl = await FindNewThreadUrlAsync(
            forumUrl: forumUrl,
            title: title,
            username: username,
            cancellationToken: cancellationToken
        );

        if (threadUrl is null)
        {
            return null;
        }

        var document = await GetDocumentAsync(threadUrl, cancellationToken);
        return GetPostUrl(FindFirstPostOfUser(document, username));
    }

    private async Task<string?> FindNewThreadUrlAsync(
        string? forumUrl,
        string title,
        string username,
        CancellationToken cancellationToken
    )
    {
        if (!string.IsNullOrWhiteSpace(forumUrl))
        {
            var listingUrl = forumUrl.TrimEnd('/') + "/?order=post_date&direction=desc";
            var listing = await GetDocumentAsync(listingUrl, cancellationToken);
            var listedHref = FindThreadHrefInListing(listing, title, username);
            if (listedHref is not null)
            {
                return new Uri(baseUri, listedHref).ToString();
            }
        }

        IReadOnlyList<ExistingThread> threads;

        try
        {
            threads = await SearchThreadsAsync(
                keywords: title,
                forumUrl: forumUrl,
                cancellationToken: cancellationToken
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }

        ExistingThread? matchedThread = null;
        foreach (var thread in threads)
        {
            var document = await GetDocumentAsync(thread.Url, cancellationToken);
            if (FindFirstPostOfUser(document, username) is not null)
            {
                matchedThread = thread;
                break;
            }
        }

        return matchedThread?.Url;
    }

    private static string? FindThreadHrefInListing(
        IDocument document,
        string title,
        string username
    )
    {
        var normalizedTitle = LowercaseAndReplaceNonAlphanumericWithSpaces(title);

        var rows = document
            .QuerySelectorAll(".structItem--thread")
            .Where(row =>
                string.Equals(
                    row.GetAttribute("data-author"),
                    username,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            .ToList();

        var matched = rows.FirstOrDefault(row =>
            LowercaseAndReplaceNonAlphanumericWithSpaces(
                    row.QuerySelector(".structItem-title")?.TextContent ?? string.Empty
                )
                .Contains(normalizedTitle, StringComparison.Ordinal)
        ) ?? rows.FirstOrDefault();

        return matched
            ?.QuerySelectorAll(".structItem-title a")
            .LastOrDefault()
            ?.GetAttribute("href");
    }

    private string? GetPostUrl(IElement? post)
    {
        if (post is null)
        {
            return null;
        }

        var href = post.QuerySelector(".message-attribution-main a")?.GetAttribute("href")
            ?? post.QuerySelectorAll("a")
                .Select(anchor => anchor.GetAttribute("href"))
                .FirstOrDefault(value =>
                    !string.IsNullOrWhiteSpace(value)
                    && value.Contains("post-", StringComparison.Ordinal)
                );

        return string.IsNullOrWhiteSpace(href) ? null : new Uri(baseUri, href).ToString();
    }

    private static IElement? FindFirstPostOfUser(IDocument document, string username)
    {
        return document
            .QuerySelectorAll("article.message--post")
            .FirstOrDefault(post => IsPostOfUser(post, username));
    }

    private static IElement? FindLastPostOfUser(IDocument document, string username)
    {
        return document
            .QuerySelectorAll("article.message--post")
            .LastOrDefault(post => IsPostOfUser(post, username));
    }

    private static bool IsPostOfUser(IElement post, string username)
    {
        return string.Equals(
            post.GetAttribute("data-author"),
            username,
            StringComparison.OrdinalIgnoreCase
        );
    }

    private static string LowercaseAndReplaceNonAlphanumericWithSpaces(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
            else if (builder.Length > 0 && builder[builder.Length - 1] != ' ')
            {
                builder.Append(' ');
            }
        }

        return builder.ToString().Trim();
    }

    private static int GetLastPageNumber(IDocument document)
    {
        return document
            .QuerySelectorAll(".pageNav-main .pageNav-page a")
            .Select(link => int.TryParse(link.TextContent.Trim(), out var page) ? page : 1)
            .DefaultIfEmpty(1)
            .Max();
    }

    private List<NodeBuilder> ReadSubforums(IElement card)
    {
        var subforums = new List<NodeBuilder>();
        var alreadyAddedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (
            var link in card.QuerySelectorAll(
                ".node-subNodesFlat a, .node-subForums a, .subNodeFlatList a, .node-extra a"
            )
        )
        {
            var href = link.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href))
            {
                continue;
            }

            var uri = new Uri(baseUri, href);
            if (!IsSubforumLink(link, uri))
            {
                continue;
            }

            var absolute = uri.ToString();
            if (alreadyAddedUrls.Add(absolute))
            {
                subforums.Add(
                    new NodeBuilder(
                        new ForumTargetId(absolute),
                        link.TextContent.Trim(),
                        canReceivePosts: true
                    )
                );
            }
        }

        return subforums;
    }

    private static bool IsSubforumLink(IElement link, Uri uri)
    {
        return link.ClassList.Contains("subNodeLink--forum")
            || uri.AbsolutePath.Contains("/forums/", StringComparison.Ordinal);
    }

    private ForumTargetId ReadForumTargetId(IElement card)
    {
        var titleLink = card.QuerySelector(".node-title a");
        var href = titleLink?.GetAttribute("href");
        if (!string.IsNullOrWhiteSpace(href))
        {
            return new ForumTargetId(new Uri(baseUri, href).ToString());
        }

        return new ForumTargetId(
            card.Id ?? card.QuerySelector(".node-title")?.TextContent.Trim() ?? string.Empty
        );
    }

    private static string ReadNodeTitle(IElement card)
    {
        var titleLink = card.QuerySelector(".node-title a") ?? card.QuerySelector(".node-title");
        return titleLink?.TextContent.Trim() ?? string.Empty;
    }

    private async Task SaveDraftAsync(
        Uri draftUrl,
        IReadOnlyCollection<KeyValuePair<string, string>> fields,
        string token,
        CancellationToken cancellationToken
    )
    {
        var form = new List<KeyValuePair<string, string>>(fields)
        {
            new("_xfToken", token),
            new("_xfResponseType", "json"),
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, draftUrl);
        request.Content = new FormUrlEncodedContent(form);
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (
            !body.Contains("\"status\": \"ok\"", StringComparison.Ordinal)
            && !body.Contains("\"status\":\"ok\"", StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"Draft save did not return ok: {body[..Math.Min(body.Length, 200)]}"
            );
        }
    }

    private async Task<SubmittedPost> SubmitFormAsync(
        Uri pageUrl,
        string textInFormActionUrl,
        List<KeyValuePair<string, string>> fieldValuesToSubmit,
        CancellationToken cancellationToken,
        bool keepExistingFieldValues = false
    )
    {
        var document = await GetDocumentAsync(pageUrl.ToString(), cancellationToken);

        var form = FindForm(document, textInFormActionUrl)
            ?? throw new InvalidOperationException(
                $"Could not locate the '{textInFormActionUrl}' form at {pageUrl}."
            );

        var fields = keepExistingFieldValues
            ? CollectFormFields(form, fieldValuesToSubmit)
            : CollectHiddenFields(form, fieldValuesToSubmit);

        fields.AddRange(fieldValuesToSubmit);

        if (fields.TrueForAll(field => field.Key != "_xfToken"))
        {
            fields.Add(new KeyValuePair<string, string>("_xfToken", GetCsrfToken(document)));
        }

        fields.Add(new KeyValuePair<string, string>("_xfResponseType", "json"));

        using var request = new HttpRequestMessage(HttpMethod.Post, GetFormActionUrl(form, pageUrl))
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new SubmittedPost(ReadRedirectUrlFromJsonResponse(body));
    }

    private static IElement? FindForm(IDocument document, string textInFormActionUrl)
    {
        return document
            .QuerySelectorAll("form")
            .FirstOrDefault(form =>
                form.GetAttribute("action")?.Contains(textInFormActionUrl, StringComparison.Ordinal)
                == true
            );
    }

    private static List<KeyValuePair<string, string>> CollectFormFields(
        IElement form,
        List<KeyValuePair<string, string>> fieldValuesToSubmit
    )
    {
        var fieldNamesNotCopiedFromForm = GetFieldNamesNotCopiedFromForm(fieldValuesToSubmit);
        var fields = new List<KeyValuePair<string, string>>();

        foreach (var control in form.QuerySelectorAll("input, select, textarea"))
        {
            var name = control.GetAttribute("name");

            if (
                string.IsNullOrEmpty(name)
                || fieldNamesNotCopiedFromForm.Contains(RemoveArraySuffixFromFieldName(name))
            )
            {
                continue;
            }

            fields.AddRange(
                ReadControlValues(control)
                    .Select(value => new KeyValuePair<string, string>(name, value))
            );
        }

        return fields;
    }

    private static IReadOnlyList<string> ReadControlValues(IElement control)
    {
        return control switch
        {
            IHtmlSelectElement select => select
                .SelectedOptions.Select(option => option.Value)
                .ToList(),
            IHtmlTextAreaElement textArea => [textArea.Value],
            IHtmlInputElement input => ReadInputValues(input),
            _ => [],
        };
    }

    private static IReadOnlyList<string> ReadInputValues(IHtmlInputElement input)
    {
        if (input.Type is "submit" or "reset" or "button" or "image" or "file")
        {
            return [];
        }

        return input.Type is "checkbox" or "radio" && !input.IsChecked ? [] : [input.Value];
    }

    private static List<KeyValuePair<string, string>> CollectHiddenFields(
        IElement form,
        List<KeyValuePair<string, string>> fieldValuesToSubmit
    )
    {
        var fieldNamesNotCopiedFromForm = GetFieldNamesNotCopiedFromForm(fieldValuesToSubmit);

        return form.QuerySelectorAll("input[type='hidden']")
            .Select(input => new KeyValuePair<string, string>(
                input.GetAttribute("name") ?? string.Empty,
                input.GetAttribute("value") ?? string.Empty
            ))
            .Where(field =>
                field.Key.Length > 0
                && !fieldNamesNotCopiedFromForm.Contains(RemoveArraySuffixFromFieldName(field.Key))
            )
            .ToList();
    }

    private static HashSet<string> GetFieldNamesNotCopiedFromForm(
        List<KeyValuePair<string, string>> fieldValuesToSubmit
    )
    {
        return fieldValuesToSubmit
            .Select(field => RemoveArraySuffixFromFieldName(field.Key))
            .Append("_xfResponseType")
            .ToHashSet(StringComparer.Ordinal);
    }

    private Uri GetFormActionUrl(IElement form, Uri pageUrl)
    {
        var action = form.GetAttribute("action");
        return string.IsNullOrWhiteSpace(action) ? pageUrl : new Uri(baseUri, action);
    }

    private static string RemoveArraySuffixFromFieldName(string name)
    {
        return name.EndsWith("[]", StringComparison.Ordinal) ? name[..^2] : name;
    }

    private string ReadRedirectUrlFromJsonResponse(string body)
    {
        using var json = ParseJson(body);
        var root = json.RootElement;

        if (root.ValueKind is not JsonValueKind.Object)
        {
            throw new InvalidOperationException(CreateUnexpectedResponseMessage(body));
        }

        if (ReadErrorMessages(root) is { Count: > 0 } errors)
        {
            throw new InvalidOperationException(
                $"XenForo rejected the post: {string.Join(" | ", errors)}"
            );
        }

        var status = ReadString(root, "status");
        var redirect = ReadString(root, "redirect");

        if (
            !string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(redirect)
        )
        {
            throw new InvalidOperationException(CreateUnexpectedResponseMessage(body));
        }

        return new Uri(baseUri, redirect).ToString();
    }

    private static JsonDocument ParseJson(string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(CreateUnexpectedResponseMessage(body), exception);
        }
    }

    private List<string> ReadErrorMessages(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors))
        {
            return [];
        }

        IEnumerable<string?> texts = errors.ValueKind switch
        {
            JsonValueKind.Array => errors.EnumerateArray().Select(ReadErrorText),
            JsonValueKind.Object => errors
                .EnumerateObject()
                .Select(property => ReadErrorText(property.Value)),
            JsonValueKind.String => [errors.GetString()],
            _ => [],
        };

        return texts
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Select(text => StripHtml(text!))
            .Where(text => text.Length > 0)
            .ToList();
    }

    private static string? ReadErrorText(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Object => ReadString(element, "message") ?? ReadString(element, "error"),
            _ => null,
        };
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        return
            element.TryGetProperty(propertyName, out var property)
            && property.ValueKind is JsonValueKind.String
            ? property.GetString()
            : null;
    }

    private string StripHtml(string value)
    {
        return parser.ParseDocument(value).Body?.TextContent.Trim() ?? value.Trim();
    }

    private static string CreateUnexpectedResponseMessage(string body)
    {
        return $"Unexpected XenForo response to the post: {body[..Math.Min(body.Length, 200)]}";
    }

    private async Task<(string Token, Uri DraftUrl)> GetCsrfTokenAndDraftUrlAsync(
        Uri pageUrl,
        CancellationToken cancellationToken
    )
    {
        var document = await GetDocumentAsync(pageUrl.ToString(), cancellationToken);
        var token = GetCsrfToken(document);

        var draftHref = document.QuerySelector("[data-draft-url]")?.GetAttribute("data-draft-url");
        var draftUrl = string.IsNullOrWhiteSpace(draftHref)
            ? new Uri(CreateUriWithTrailingSlash(pageUrl.ToString()), "draft")
            : new Uri(baseUri, draftHref);

        return (token, draftUrl);
    }

    private async Task<IHtmlDocument> GetDocumentAsync(
        string url,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, url));
        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await ParseResponseDocumentAsync(response, cancellationToken);
    }

    private async Task<IHtmlDocument> ParseResponseDocumentAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        return await parser.ParseDocumentAsync(html, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken,
        int redirectCount = 0
    )
    {
        var requestUri = request.RequestUri!;
        if (requestUri.Scheme != baseUri.Scheme || requestUri.Authority != baseUri.Authority)
        {
            throw new InvalidOperationException(
                "The forum request points to a different site. Configure the forum's final URL after redirects."
            );
        }

        request.Headers.Remove("Cookie");
        var cookieHeader = cookies.GetCookieHeader(requestUri);
        if (cookieHeader.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        var response = await http.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var cookie in setCookies)
            {
                cookies.SetCookies(requestUri, cookie);
            }
        }

        if (
            response.Headers.Location is null
            || response.StatusCode
                is not (
                    HttpStatusCode.MovedPermanently
                    or HttpStatusCode.Redirect
                    or HttpStatusCode.SeeOther
                    or HttpStatusCode.TemporaryRedirect
                    or HttpStatusCode.PermanentRedirect
                )
        )
        {
            return response;
        }

        using (response)
        {
            if (redirectCount == 10)
            {
                throw new HttpRequestException("Too many redirects from the forum.");
            }

            var redirectUri = new Uri(requestUri, response.Headers.Location);
            var useGet =
                response.StatusCode == HttpStatusCode.SeeOther
                || (
                    request.Method == HttpMethod.Post
                    && response.StatusCode
                        is HttpStatusCode.MovedPermanently
                            or HttpStatusCode.Redirect
                );

            using var redirectedRequest = new HttpRequestMessage(
                useGet ? HttpMethod.Get : request.Method,
                redirectUri
            );

            if (!useGet)
            {
                redirectedRequest.Content = request.Content;
            }

            foreach (var header in request.Headers)
            {
                redirectedRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            return await SendAsync(
                request: redirectedRequest,
                cancellationToken: cancellationToken,
                redirectCount: redirectCount + 1
            );
        }
    }

    private static string GetCsrfToken(IDocument document)
    {
        var token = document.QuerySelector("html")?.GetAttribute("data-csrf")
            ?? document.QuerySelector("input[name='_xfToken']")?.GetAttribute("value");

        return string.IsNullOrWhiteSpace(token)
            ? throw new InvalidOperationException("Could not locate the XenForo CSRF token.")
            : token;
    }

    private static int? ExtractNodeId(string? forumUrl)
    {
        if (string.IsNullOrWhiteSpace(forumUrl))
        {
            return null;
        }

        var match = NodeIdPattern().Match(forumUrl.TrimEnd('/'));
        return match.Success
            ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
            : null;
    }

    private static string? ExtractPostId(string postUrl)
    {
        var match = PostIdPattern().Match(postUrl);

        return match.Success ? match.Groups[1].Value : null;
    }

    private static Uri CreateUriWithTrailingSlash(string url)
    {
        return new Uri(url.EndsWith('/') ? url : url + "/");
    }

    public void Dispose()
    {
        http.Dispose();
    }

    [GeneratedRegex(@"(\d+)$")]
    private static partial Regex NodeIdPattern();

    [GeneratedRegex(@"(?:/posts/|post-)(\d+)")]
    private static partial Regex PostIdPattern();

    private sealed record DownloadedPage(IHtmlDocument Document, string? ErrorMessage);

    private sealed class NodeBuilder(ForumTargetId id, string title, bool canReceivePosts)
    {
        public List<NodeBuilder> Children { get; } = [];

        public ForumTargetNode Build()
        {
            return new ForumTargetNode(
                Id: id,
                Title: title,
                CanReceivePosts: canReceivePosts,
                Children: Children.Select(child => child.Build()).ToList(),
                NumericNodeId: ExtractNodeId(id.Value)?.ToString(CultureInfo.InvariantCulture)
            );
        }
    }
}
