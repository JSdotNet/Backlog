using System.Net;
using System.Net.Http.Headers;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Puts the device's short-lived token on an outgoing sync request.
/// <para>
/// No refresh-and-retry on a 401 (inherited ADR 0015: never retry an authentication failure).
/// It does drop the token that earned the 401, since a fresh token can be refused when the
/// service's signing key changes; the next call then goes back to the token endpoint.
/// </para>
/// <para>
/// Whether the work is tried again is the caller's, on <see cref="SyncTokenProvider.TokensRefused"/>
/// (<see cref="RefusedTokenRerun"/>).
/// With no token the request goes out unauthenticated, so the service's own 401 is the answer.
/// </para>
/// </summary>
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
