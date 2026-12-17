using System.Text.Json;
using System.Text.Json.Serialization;

namespace Backlog.Infrastructure.Cosmos;

/// <summary>
/// The one JSON contract for the account — both the <c>tasks</c> container and
/// the <c>sessions</c> container beside it. Nulls are dropped on write.
/// </summary>
/// <remarks>
/// A contract, not a style: camelCase yields the <c>/ownerId</c> partition key and the
/// indexed paths the AppHost and <c>infra/sync/main.bicep</c> declare, and an absent
/// <c>ttl</c> means "keep forever" where a written <c>null</c> would not.
/// </remarks>
public static class ReplicaDocumentSerialization
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The text form of an id, for <c>id</c>, <c>ownerId</c>,
    /// <c>deviceId</c> and <c>machineId</c> alike. <c>"D"</c> because that is
    /// what the local SQLite store already writes, so the same task or machine
    /// has one spelling everywhere and no layer has to normalise another's.</summary>
    public static string Key(Guid value) => value.ToString("D");
}
