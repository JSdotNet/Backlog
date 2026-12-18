using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Services;

/// <summary>A minted access token and when it stops being accepted.</summary>
public readonly record struct DeviceToken(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>
/// Turns an owner scope into the short-lived token the rest of the API reads it
/// back out of.
/// <para>
/// A port because signing needs a key and a validation configuration the host owns: the sync
/// service registers the implementation beside its own <c>TokenValidationParameters</c>, so the
/// two cannot drift.
/// </para>
/// </summary>
public interface IDeviceTokenIssuer
{
    DeviceToken Issue(OwnerScope scope);
}
