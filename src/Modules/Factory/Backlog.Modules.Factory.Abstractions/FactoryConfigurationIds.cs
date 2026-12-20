using System.Security.Cryptography;
using System.Text;

namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// The id a repository's factory record has, the same on every device (local ADR 0094 §22), so
/// two desktops that each seeded a repository write one document between them, as local ADR
/// 0089 §14 does for a devbook subject's state.
/// </summary>
public static class FactoryConfigurationIds
{
    /// <summary>The record kind of the lanes.</summary>
    public const string ConfigurationKind = "configuration";

    /// <summary>The record kind of the autonomy record.</summary>
    public const string AutonomyKind = "autonomy";

    /// <summary>
    /// The first sixteen bytes of SHA-256 over the UTF-8 of <c>factory\n&lt;alias&gt;\n&lt;kind&gt;</c>,
    /// the alias as <see cref="AliasKey"/> folds it, stamped as a version-5-shaped GUID.
    /// </summary>
    public static Guid For(string repositoryAlias, string kind = ConfigurationKind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"factory\n{AliasKey(repositoryAlias)}\n{kind}"));

        var bytes = digest.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>A repository alias as the Factory keys it: trimmed and lower-cased, so
    /// <c>JSdotNet/Backlog</c> and <c>jsdotnet/backlog</c> are one record.</summary>
    public static string AliasKey(string? repositoryAlias) =>
        (repositoryAlias ?? string.Empty).Trim().ToLowerInvariant();
}
