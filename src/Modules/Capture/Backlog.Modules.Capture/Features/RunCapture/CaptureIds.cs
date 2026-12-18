using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Capture.Abstractions;

namespace Backlog.Modules.Capture.Features.RunCapture;

/// <summary>
/// The id a capture is delivered under: an RFC 9562 version 8 name-based UUID (SHA-256) over
/// <c>capture:{slug}:{externalId}</c>, so the same entry always gets the same id.
/// </summary>
/// <remarks>
/// Decision: local ADR 0017 §2. The scheme is pinned by a test: changing the prefix, hash or
/// slug spelling re-delivers every entry ever captured.
/// </remarks>
internal static class CaptureIds
{
    public static Guid For(CaptureSourceKind kind, string externalId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalId);

        var name = Encoding.UTF8.GetBytes($"capture:{CaptureSourceKinds.Slug(kind)}:{externalId}");

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(name, hash);

        // The version and variant bits are what make this a well-formed UUID
        // rather than sixteen bytes of digest.
        var id = hash[..16];
        id[6] = (byte)((id[6] & 0x0F) | 0x80);
        id[8] = (byte)((id[8] & 0x3F) | 0x80);

        return new Guid(id, bigEndian: true);
    }
}
