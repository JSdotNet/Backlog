using System.Security.Cryptography;
using System.Text;

namespace Backlog.Infrastructure;

/// <summary>
/// One secret value in a per-user settings file, sealed under the signed-in Windows
/// user: a GitHub token, the Claude admin key, the Azure Maps key, an MCP grant's secret.
/// Sealed, it reads <c>dpapi:</c> and the base64 of a <see cref="UserDpapi"/> envelope.
/// A value without the prefix is plaintext, read as it is and reported so the store can
/// seal it; an envelope this user cannot open reads as no secret. Off Windows, in a
/// development harness only, the value stays plaintext.
/// </summary>
/// <remarks>Decision: local ADR 0030 §2; linked into the Claude, Events and file-system adapters as a <c>Compile</c> item.</remarks>
internal static class SecretEnvelope
{
    /// <summary>What marks a stored value as sealed.</summary>
    internal const string Prefix = "dpapi:";

    /// <summary>The form <paramref name="secret"/> is written in; null or blank
    /// stays null.</summary>
    internal static string? Seal(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return null;
        if (!OperatingSystem.IsWindows()) return secret;

        var plaintext = Encoding.UTF8.GetBytes(secret);

        try
        {
            return Prefix + UserDpapi.Seal(plaintext);
        }
        finally
        {
            Array.Clear(plaintext);
        }
    }

    /// <summary>
    /// The secret a stored value holds, or null when there is none or this user
    /// cannot open it. <paramref name="wasPlaintext"/> is true for a value an
    /// earlier release wrote in the clear on a platform that can seal it — the
    /// caller's cue to write it back sealed.
    /// </summary>
    internal static string? Open(string? stored, out bool wasPlaintext)
    {
        wasPlaintext = false;

        if (string.IsNullOrWhiteSpace(stored)) return null;

        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            wasPlaintext = OperatingSystem.IsWindows();
            return stored;
        }

        if (!OperatingSystem.IsWindows() || stored.Length == Prefix.Length) return null;

        try
        {
            var plaintext = UserDpapi.Open(stored[Prefix.Length..]);

            var secret = Encoding.UTF8.GetString(plaintext);
            Array.Clear(plaintext);

            return string.IsNullOrWhiteSpace(secret) ? null : secret;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
