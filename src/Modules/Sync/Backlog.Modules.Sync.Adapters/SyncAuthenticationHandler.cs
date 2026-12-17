using System.Net;
using System.Net.Http.Headers;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Puts the device's short-lived token on an outgoing sync request. With no token the request goes
/// out unauthenticated, so the service's own 401 is the answer.
/// </summary>
/// <remarks>
/// No refresh-and-retry on a 401: it only drops the token, so the next call fetches a new one.
/// Whether the work runs again is the caller's, on <see cref="SyncTokenProvider.TokensRefused"/>
/// (<see cref="RefusedTokenRerun"/>).
/// </remarks>
/// <remarks>Rule: .devbook/arc42/adr/guidelines/0015-resilience-for-outbound-dependencies.md</remarks>
public sealed class SyncAuthenticationHandler(SyncTokenProvider tokens) : DelegatingHandler
{
    private readonly SyncTokenProvider _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var token = await _tokens.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        // Only when this request actually carried one: a 401 earned by a request
        // with no Authorization header at all is the ordinary answer to an
        // unpaired device, and says nothing about any token.
        if (response.StatusCode == HttpStatusCode.Unauthorized && token is not null)
        {
            _tokens.Refused();
        }

        return response;
    }
}
