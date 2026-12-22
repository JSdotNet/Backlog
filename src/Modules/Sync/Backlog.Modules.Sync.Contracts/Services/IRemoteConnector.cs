using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Modules.Sync.Contracts.Services;

/// <summary>
/// The claude.ai remote connector as the owner's desktop manages it on the sync service:
/// where its client secret stands, minting a new one, and revoking it.
/// Sync declares it and its client adapters answer it (<c>RemoteConnectorClient</c>); the MCP
/// server page's Remote connector card reads it, so the shell sees no adapter.
/// <para>
/// The desktop keeps nothing of the connector: the caller shows the secret
/// <see cref="CreateSecretAsync"/> hands back once and drops it.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-the-connector-secret-is-shown-once-to-the-owner; local ADR 0093 §19</remarks>
public interface IRemoteConnector
{
    /// <summary>Whether this device holds a credential, so the owner calls have a bearer to
    /// carry. A device that never paired has nothing to manage the connector with.</summary>
    bool IsPaired { get; }

    /// <summary>Whether a secret exists, when it was made and last used, and the client id
    /// and redirect URI to enter in claude.ai. Never the secret.</summary>
    Task<Result<ConnectorStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Mints a new secret, replacing any previous one, and answers its plaintext
    /// once.</summary>
    Task<Result<ConnectorSecretResponse>> CreateSecretAsync(CancellationToken cancellationToken = default);

    /// <summary>Revokes the secret, and with it every refresh token issued under it.</summary>
    Task<Result> RevokeSecretAsync(CancellationToken cancellationToken = default);
}
