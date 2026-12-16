using System.Security.Cryptography;
using System.Text;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Services;

/// <summary>How a secret is stored, and how a presented one is checked against
/// what was stored.</summary>
public interface ICredentialHasher
{
    /// <summary>The stored form of a secret, as lower-case hex.</summary>
    string Hash(string secret);

    /// <summary>Whether <paramref name="secret"/> is the one
    /// <paramref name="expectedHash"/> was made from.</summary>
    bool Matches(string secret, string expectedHash);
}

/// <summary>
/// Plain SHA-256, no salt and no work factor — right here, wrong for a password.
/// <para>
/// Nothing hashed is chosen by a person: a credential is 256 random bits and a pairing code
/// is single-use for ten minutes, so a work factor prices no guess and would slow every sync.
/// </para>
/// <para>
/// The comparison is <see cref="CryptographicOperations.FixedTimeEquals"/>, never <c>==</c>.
/// Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-presented-secret-is-compared-in-constant-time
/// </para>
/// </summary>
public sealed class Sha256CredentialHasher : ICredentialHasher
{
    /// <summary>
    /// A presented secret is compared in constant time (local ADR 0079;
    /// <c>.devbook/domain/sync/domain.invariants.md</c>): a registration credential against its
    /// stored hash here, and a cursor against its signature in the sync service's cursor codec.
    /// The callers code a violation with this rule's id (local ADR 0079 §3), and the sync edge
    /// publishes it as the codes the clients already read: <c>device.credential_invalid</c> for a
    /// credential, <c>sync.cursor_malformed</c> for a cursor on a pull.
    /// </summary>
    public static readonly Guard<(byte[] Presented, byte[] Expected)> SecretComparedInConstantTime =
        Rule.Guard<(byte[] Presented, byte[] Expected)>(
            "sync.device.secret-compared-in-constant-time",
            secrets => CryptographicOperations.FixedTimeEquals(secrets.Presented, secrets.Expected),
            "The presented secret is not the one on file.");

    public string Hash(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    }

    public bool Matches(string secret, string expectedHash)
    {
        if (secret is null || string.IsNullOrEmpty(expectedHash))
        {
            return false;
        }

        return SecretComparedInConstantTime.Check((
            Encoding.UTF8.GetBytes(Hash(secret)),
            Encoding.UTF8.GetBytes(expectedHash)));
    }
}
