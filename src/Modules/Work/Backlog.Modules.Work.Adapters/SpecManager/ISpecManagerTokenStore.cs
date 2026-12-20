using System.Text.Json.Serialization;

namespace Backlog.Modules.Work.Adapters.SpecManager;

/// <summary>
/// Where what a spec-manager installation gave this machine is kept, one entry per
/// base URL: the client registration and, while someone is signed in, the token
/// pair.
/// <para>
/// A port of its own because a refresh token is a long-lived secret (local ADR 0102 §7).
/// </para>
/// </summary>
public interface ISpecManagerTokenStore
{
    /// <summary>What is kept for the installation at <paramref name="baseUrl"/>, or
    /// null when nothing is.</summary>
    SpecManagerCredential? Get(string baseUrl);

    /// <summary>Keeps <paramref name="credential"/> for <paramref name="baseUrl"/>,
    /// replacing what was kept. Throws when it could not be kept; the caller says so
    /// to the person.</summary>
    void Save(string baseUrl, SpecManagerCredential credential);

    /// <summary>Forgets everything kept for <paramref name="baseUrl"/>.</summary>
    void Remove(string baseUrl);
}

/// <summary>
/// What one spec-manager installation gave this machine. A signed-out entry keeps
/// <see cref="ClientId"/>, so a sign-in does not register a new client each time.
/// <see cref="ToString"/> names no token.
/// </summary>
/// <param name="ClientId">The id dynamic client registration answered with.</param>
/// <param name="RedirectUri">The registered redirect URI, before the loopback port.</param>
/// <param name="AccessToken">The bearer for the REST calls, or null.</param>
/// <param name="AccessTokenExpiresAt">When <paramref name="AccessToken"/> expires.</param>
/// <param name="RefreshToken">What a new pair is asked for with; rotated on every refresh.</param>
/// <param name="AccountName">Who is signed in, as the installation names them.</param>
/// <param name="SignedInAt">When the sign-in happened.</param>
/// <param name="FirstSignedInAt">When this machine first signed in, kept through every
/// sign-out; null where not recorded (<paramref name="SignedInAt"/> stands in). It bounds
/// which notifications arrive: .devbook/domain/notifications/requirements.md#requirement-a-spec-manager-notification-arrives-as-an-alert-and-is-read-in-both-places</param>
public sealed record SpecManagerCredential(
    string ClientId,
    string RedirectUri,
    string? AccessToken = null,
    DateTimeOffset? AccessTokenExpiresAt = null,
    string? RefreshToken = null,
    string? AccountName = null,
    DateTimeOffset? SignedInAt = null,
    DateTimeOffset? FirstSignedInAt = null)
{
    /// <summary>Whether someone is signed in: there is a token pair to call
    /// with.</summary>
    [JsonIgnore]
    public bool IsSignedIn => !string.IsNullOrEmpty(RefreshToken) || !string.IsNullOrEmpty(AccessToken);

    /// <summary>When this machine first signed in to the installation:
    /// <see cref="FirstSignedInAt"/>, else — on an entry kept before it was recorded —
    /// <see cref="SignedInAt"/>; null when it never did.</summary>
    [JsonIgnore]
    public DateTimeOffset? FirstSignIn => FirstSignedInAt ?? SignedInAt;

    /// <summary>The same registration with the tokens and the account dropped, and the first
    /// sign-in moment kept.</summary>
    public SpecManagerCredential SignedOut() => new(ClientId, RedirectUri, FirstSignedInAt: FirstSignIn);

    public override string ToString() =>
        $"SpecManagerCredential {{ ClientId = {ClientId}, SignedIn = {IsSignedIn}, AccountName = {AccountName} }}";
}
