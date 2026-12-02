using System.Text.Json;
using System.Text.Json.Serialization;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// How an owned collection is written into a JSON column, the same way in every owner's
/// table: names as declared, so a column reads like the domain does, and nulls dropped,
/// because an absent note and a null note are the same absent note.
/// </summary>
public static class SqliteJsonColumns
{
    /// <summary>The options every JSON column is written and read with.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The column text for <paramref name="items"/>; <c>[]</c> when empty.</summary>
    public static string Write<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Count == 0 ? "[]" : JsonSerializer.Serialize(items, Options);
    }

    /// <summary>The items a column holds; none when it is empty or null.</summary>
    public static List<T> Read<T>(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<T>>(json, Options) ?? [];
}
