namespace Backlog.Modules.Inbox.Abstractions;

/// <summary>The kinds of entry a single route may make, and the one reading of
/// the word a caller names one by.</summary>
public static class InboxEntryTypes
{
    /// <summary>The entry types a single route may name.</summary>
    public static readonly IReadOnlyList<string> All = ["prompt", "task", "test"];

    /// <summary>The vocabulary's own word for <paramref name="entryType"/> —
    /// trimmed, compared case-insensitively, answered lower-case — or null when
    /// it is blank or not one of <see cref="All"/>. The route refuses what this
    /// does not know, and the adapter writes only what it answers.</summary>
    public static string? Of(string? entryType)
    {
        var asked = entryType?.Trim();
        return string.IsNullOrEmpty(asked)
            ? null
            : All.FirstOrDefault(type => string.Equals(type, asked, StringComparison.OrdinalIgnoreCase));
    }
}
