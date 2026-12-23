namespace Backlog.SharedKernel.Metadata;

/// <summary>
/// A devbook subject's state as a record's headline draws it: a decision record's
/// or a debt record's state, who set it and on which day. Every value is display
/// text, handed down by a panel from the subject store, never read from the
/// <c>meta</c> fence (local ADR 0089 §9).
/// </summary>
/// <param name="Kind">The subject's kind as the contract names it —
/// <c>decision</c>, <c>debt</c> — which leads the statement.</param>
/// <param name="State">The state, or null for a subject nobody has set one on.</param>
/// <param name="By">Who set it, as the reader should see them.</param>
/// <param name="At">The day it was set, <c>YYYY-MM-DD</c>.</param>
public sealed record MetadataSubjectState(string Kind, string? State, string? By = null, string? At = null)
{
    /// <summary>The states a reader may pick, in workflow order; empty where the
    /// state is read-only.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Whether a state has been set at all.</summary>
    public bool HasState => !string.IsNullOrWhiteSpace(State);

    /// <summary>Whether the state may be changed where it is drawn.</summary>
    public bool IsSelectable => Options.Count > 0;

}
