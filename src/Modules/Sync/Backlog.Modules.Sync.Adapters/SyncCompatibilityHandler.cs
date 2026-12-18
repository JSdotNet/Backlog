using System.Net;
using System.Text;
using System.Text.Json;

using Backlog.Modules.Sync.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Sends nothing to a sync service newer than this app, and answers in its
/// place with a 426 ProblemDetails carrying <see cref="SyncErrorCodes.ClientOutdated"/>
/// and <see cref="SyncCompatibility.UpdateRequiredMessage"/>.
/// </summary>
/// <remarks>
/// It sits after <see cref="SyncAuthenticationHandler"/> in each pipeline, so its
/// <c>GET /</c> probe carries no token and never passes through itself.
/// Decision: local ADR 0005 §Version compatibility
/// </remarks>
public sealed class SyncCompatibilityHandler(SyncCompatibility compatibility) : DelegatingHandler
{
    private const int UpgradeRequired = 426;

    private readonly SyncCompatibility _compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri is { IsAbsoluteUri: true } address
            && await _compatibility
                .UpdateRequiredForAsync(address, (probe, token) => base.SendAsync(probe, token), cancellationToken)
                .ConfigureAwait(false))
        {
            return Outdated(request);
        }

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static HttpResponseMessage Outdated(HttpRequestMessage request)
    {
        var problem = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = $"https://backlog.jsdotnet.dev/problems/{SyncErrorCodes.ClientOutdated}",
            ["title"] = "Update required",
            ["status"] = UpgradeRequired,
            ["detail"] = SyncCompatibility.UpdateRequiredMessage,
            ["code"] = SyncErrorCodes.ClientOutdated
        });

        return new HttpResponseMessage((HttpStatusCode)UpgradeRequired)
        {
            ReasonPhrase = "Upgrade Required",
            RequestMessage = request,
            Content = new StringContent(problem, Encoding.UTF8, "application/problem+json")
        };
    }
}
