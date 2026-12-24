using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Backlog.Infrastructure;

/// <summary>
/// The one DPAPI seal every per-user secret on disk is kept under:
/// <see cref="ProtectedData"/> under <see cref="DataProtectionScope.CurrentUser"/>, no
/// entropy, the envelope as base64 text. <see cref="SecretEnvelope"/> seals one value with
/// it; the sync device credential, the device signing key and the spec-manager tokens seal
/// a whole file, in the format each already had on disk. Opening throws
/// <see cref="FormatException"/> or <see cref="CryptographicException"/>, which each
/// caller reads its own way.
/// </summary>
/// <remarks>Decision: local ADR 0102 §7; linked into the Claude, Events, file-system, Sync and spec-manager adapters as a <c>Compile</c> item.</remarks>
[SupportedOSPlatform("windows")]
internal static class UserDpapi
{
    /// <summary><paramref name="plaintext"/> sealed under the current user, as base64.
    /// The caller clears its own buffer.</summary>
    internal static string Seal(byte[] plaintext) =>
        Convert.ToBase64String(ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser));

    /// <summary>The bytes <paramref name="envelope"/> seals. The caller clears the
    /// buffer it gets back once it has read it.</summary>
    internal static byte[] Open(string envelope) =>
        ProtectedData.Unprotect(Convert.FromBase64String(envelope), optionalEntropy: null, DataProtectionScope.CurrentUser);
}
