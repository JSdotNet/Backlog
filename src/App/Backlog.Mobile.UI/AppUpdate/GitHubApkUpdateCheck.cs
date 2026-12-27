using System.Net;
using System.Net.Http.Headers;

using Backlog.UI.Components.AppUpdate;

using Microsoft.Extensions.Logging;

namespace Backlog.Mobile.UI.AppUpdate;

/// <summary>What a check found, and — when it found something newer — the APK to install.</summary>
public sealed record ApkUpdateCheck(AppUpdateCheckResult Result, ApkRelease? Release);

/// <summary>
/// Asks GitHub whether the channel has published an APK newer than the one installed.
/// </summary>
/// <remarks>
/// Anonymous: the repository is public. A <c>User-Agent</c> is always sent because GitHub
/// refuses a request without one. Decision: .devbook/arc42/07-deployment-view.md#installation-and-updates-mobile
/// Never throws: offline, refused, malformed or slower than ten seconds all come back as
/// <see cref="AppUpdateAvailability.Failed"/>, logged at Warning.
/// </remarks>
public sealed partial class GitHubApkUpdateCheck(
    HttpClient http,
    ApkUpdateChannel channel,
    TimeProvider time,
    ILogger<GitHubApkUpdateCheck> logger)
{
    /// <summary>How long a check waits for GitHub before it gives up.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string OfflineMessage = "The update check failed. Check your connection and try again.";
    private const string RefusedMessage = "GitHub did not answer the update check. Try again later.";
    private const string UnreadableMessage = "The release list could not be read. Try again later.";

    /// <param name="installedVersionCode">The running app's versionCode; only a strictly higher one is offered.</param>
    public async Task<ApkUpdateCheck> CheckAsync(long installedVersionCode, CancellationToken cancellationToken = default)
    {
        if (!channel.IsConfigured)
        {
            return new(AppUpdateCheckResult.Unsupported(ApkUpdateChannel.DevelopmentBuildMessage), null);
        }

        using var timeout = new CancellationTokenSource(Timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using var request = Request(HttpMethod.Get, channel.ReleasesUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

            using var response = await http.SendAsync(request, linked.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    LogReadingFeed(logger, (int)response.StatusCode, channel.ReleaseFeedUri);
                    return await CheckFeedAsync(installedVersionCode, linked.Token).ConfigureAwait(false);
                }

                LogUnsuccessfulAnswer(logger, (int)response.StatusCode, channel.ReleasesUri);
                return Failed(RefusedMessage);
            }

            var json = await response.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false);
            if (!ApkReleaseFeed.TryRead(json, out var newest))
            {
                LogNotAReleaseList(logger, channel.ReleasesUri);
                return Failed(UnreadableMessage);
            }

            return newest is not null && newest.Version.VersionCode > installedVersionCode
                ? new(AppUpdateCheckResult.Available(availableVersion: newest.Version.Display), newest)
                : new(AppUpdateCheckResult.UpToDate(), null);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(logger, Timeout);
            return Failed(OfflineMessage);
        }
        catch (Exception ex)
        {
            LogCheckFailed(logger, ex);
            return Failed(cancellationToken.IsCancellationRequested ? "The update check was cancelled." : OfflineMessage);
        }
    }

    /// <summary>
    /// The same check without the API: the release feed names the versions, and each newer
    /// one's download is asked for its size, highest first, until one has an APK.
    /// </summary>
    private async Task<ApkUpdateCheck> CheckFeedAsync(long installedVersionCode, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, channel.ReleaseFeedUri);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            LogUnsuccessfulAnswer(logger, (int)response.StatusCode, channel.ReleaseFeedUri);
            return Failed(RefusedMessage);
        }

        var xml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!ReleaseTagFeed.TryRead(xml, out var tags))
        {
            LogNotAReleaseList(logger, channel.ReleaseFeedUri);
            return Failed(UnreadableMessage);
        }

        foreach (var tag in tags.TakeWhile(tag => tag.Version.VersionCode > installedVersionCode))
        {
            var apk = channel.ApkUri(tag);
            using var sizeRequest = Request(HttpMethod.Head, apk);
            // Headers only: a handler that turns HEAD into GET on the redirect would download the APK here.
            using var answer = await http
                .SendAsync(sizeRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (answer.StatusCode == HttpStatusCode.NotFound) continue;

            if (!answer.IsSuccessStatusCode)
            {
                LogUnsuccessfulAnswer(logger, (int)answer.StatusCode, apk);
                return Failed(RefusedMessage);
            }

            // The size bounds the download, so an APK that does not state one is not offered.
            if (answer.Content.Headers.ContentLength is not (> 0 and var size))
            {
                LogNoSize(logger, apk);
                return Failed(RefusedMessage);
            }

            return new(
                AppUpdateCheckResult.Available(availableVersion: tag.Version.Display),
                new ApkRelease(tag.Version, tag.Name, apk, size));
        }

        return new(AppUpdateCheckResult.UpToDate(), null);
    }

    private static HttpRequestMessage Request(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Backlog-Mobile", "1.0"));
        return request;
    }

    private static ApkUpdateCheck Failed(string message) => new(AppUpdateCheckResult.Failed(message), null);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed: GitHub answered {StatusCode} for {Uri}.")]
    private static partial void LogUnsuccessfulAnswer(ILogger logger, int statusCode, Uri uri);

    [LoggerMessage(Level = LogLevel.Information, Message = "GitHub's API refused the update check with {StatusCode}; reading {Uri} instead.")]
    private static partial void LogReadingFeed(ILogger logger, int statusCode, Uri uri);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed: GitHub stated no size for {Uri}.")]
    private static partial void LogNoSize(ILogger logger, Uri uri);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed: the answer from {Uri} was not a release list.")]
    private static partial void LogNotAReleaseList(ILogger logger, Uri uri);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed: GitHub did not answer within {Timeout}.")]
    private static partial void LogTimedOut(ILogger logger, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
