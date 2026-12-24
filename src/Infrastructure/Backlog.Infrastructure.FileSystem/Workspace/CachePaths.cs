using System.Security.Cryptography;
using System.Text;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// Turning a name into something a cache can put on disk. One copy every cache
/// folds names through: a second copy that drifted would file entries elsewhere and
/// put everything already filed out of reach.
/// </summary>
/// <remarks>Decision: local ADR 0085 §8</remarks>
public static class CachePaths
{
    /// <summary>
    /// One path segment standing for a name that may contain anything — a branch name
    /// carrying slashes and colons, a repository, a session id: a readable part, trimmed to
    /// stay under the Windows path limit, and a digest of the original that keeps names
    /// folding to the same readable form apart (<c>fix/a</c> and <c>fix-a</c>).
    /// </summary>
    /// <param name="name">What the segment should read as.</param>
    /// <param name="digestOf">What the digest is taken over, when that is not the name
    /// itself — a transcript reads as its session id but digests its whole path, so two
    /// copies under two project folders stay two entries.</param>
    public static string Safe(string name, string? digestOf = null)
    {
        var readable = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            readable.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '-');
        }

        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(digestOf ?? name)))[..8].ToLowerInvariant();

        var trimmed = readable.ToString().Trim('-');
        if (trimmed.Length > 40) trimmed = trimmed[..40];

        return trimmed.Length == 0 ? digest : $"{trimmed}-{digest}";
    }
}
