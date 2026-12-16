using System.Security.Cryptography;
using System.Text;

namespace Backlog.Modules.Work.Abstractions.Tasks.Connectors;

/// <summary>
/// The id a linked task carries, derived from the item it follows and never drawn fresh:
/// an RFC 9562 version 8 UUID over <c>linked:{connectorId}:{externalId}</c> with SHA-256,
/// on the scheme Capture's ids use.
/// </summary>
/// <remarks>Pinned by a test: a new scheme would make the next sync create every linked
/// task again beside the old.
/// Rule: .devbook/domain/work/requirements.task.md#requirement-two-devices-make-one-task-for-one-item</remarks>
public static class LinkedTaskIds
{
    public static Guid For(string connectorId, string externalId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalId);

        var name = Encoding.UTF8.GetBytes($"linked:{connectorId}:{externalId}");

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(name, hash);

        var id = hash[..16];
        id[6] = (byte)((id[6] & 0x0F) | 0x80);
        id[8] = (byte)((id[8] & 0x3F) | 0x80);

        return new Guid(id, bigEndian: true);
    }
}
