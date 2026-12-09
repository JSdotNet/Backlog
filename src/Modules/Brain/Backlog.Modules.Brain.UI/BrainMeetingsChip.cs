namespace Backlog.Modules.Brain.UI;

/// <summary>Which meetings the Meetings view lists (<c>.devbook/domain/brain/features.md#meetings</c>).
/// A view's choice, not a note's: <see cref="Abstractions.BrainMeetingState"/> stays the
/// two places a meeting note can be.</summary>
internal enum BrainMeetingsChip
{
    /// <summary>The meeting notes in the inbox area.</summary>
    ToProcess,

    /// <summary>The meeting notes filed anywhere else.</summary>
    Processed,

    /// <summary>Both.</summary>
    All,
}
