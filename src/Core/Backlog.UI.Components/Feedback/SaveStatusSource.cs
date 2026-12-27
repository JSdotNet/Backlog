namespace Backlog.UI.Components.Feedback;

/// <summary>
/// Whatever the window is currently saving, in the vocabulary of
/// .devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary. The shell's
/// footer draws it without knowing which module fills it; each module maps its own states
/// once (.devbook/architecture/adr/guidelines/0004-solution-structure.md).
/// </summary>
public interface ISaveStatusSource
{
    SaveState Current { get; }

    /// <summary>Raised when <see cref="Current"/> changes, and possibly off the
    /// renderer's thread — a debounce flush and a settle timer are both
    /// continuations.</summary>
    event Action? Changed;
}
