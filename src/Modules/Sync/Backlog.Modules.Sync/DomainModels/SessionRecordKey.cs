using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// How one machine's copy of one session is addressed in either replica:
/// <c>{machineId}:{agentKind}:{sessionId}</c>.
/// <para>
/// In the module rather than the Cosmos adapter so both adapters key the same way.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#session-record-key; single writer: local ADR 0005 §Session records</remarks>
public static class SessionRecordKey
{
    /// <summary>
    /// The separator. A colon because none of the three parts may contain one: a
    /// GUID in <c>"D"</c> format cannot, and an agent kind or session id that did
    /// would be refused at the edge before it reached a key — which is why the
    /// bound belongs there and not in an escaping scheme here.
    /// </summary>
    public const string Separator = ":";

    /// <summary>The key for one machine's copy of one session.</summary>
    public static string For(Guid machineId, SessionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return string.Join(Separator, machineId.ToString("D"), record.AgentKind, record.SessionId);
    }
}
