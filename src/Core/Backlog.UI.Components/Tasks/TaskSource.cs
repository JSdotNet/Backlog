namespace Backlog.UI.Components.Tasks;

/// <summary>
/// Where a linked task came from, in the library's own shape: this library references no
/// module, so the host fills it from <c>SourceRef</c> and the connector's descriptor.
/// </summary>
/// <param name="DisplayKey">How a person names the item, such as <c>#412</c>.</param>
/// <param name="Url">Where the item opens at the source, or null when the reference carries none.</param>
/// <param name="ConnectorName">The connector's display name, such as <c>GitHub</c>; null when this build has none by that id.</param>
/// <param name="Icon">The descriptor's icon name; drawn only when this library has that mark.</param>
/// <param name="ColorToken">The descriptor's design token, such as <c>color-primary-light</c>,
/// for the badge's ink and edge; null is the neutral tone.</param>
public sealed record TaskSource(
    string DisplayKey,
    string? Url = null,
    string? ConnectorName = null,
    string? Icon = null,
    string? ColorToken = null)
{
    /// <summary>Whether this build knows the connector the task came through.</summary>
    public bool IsKnownConnector => !string.IsNullOrWhiteSpace(ConnectorName);

    /// <summary>The source says the item cannot be worked on now.</summary>
    public bool Blocked { get; init; }

    /// <summary>Why the source says so, or null when it gave no reason.</summary>
    public string? BlockedReason { get; init; }

    /// <summary>The item carried more than one plan label; the first became the
    /// plan tag.</summary>
    public bool SeveralPlanLabels { get; init; }

    /// <summary>Done here while the source still holds the item open.</summary>
    public bool DoneHereOpenAtSource { get; init; }

    /// <summary>The item is gone from the source, so the task was archived.</summary>
    public bool RemovedAtSource { get; init; }

    /// <summary>Why the source would not finish the item when the task was finished
    /// here, or null when nothing was refused.</summary>
    public string? WriteBackRefusal { get; init; }

    /// <summary>The flags, in the order a reader acts on them: what stops the work
    /// first, then what disagrees with the source, then what was tidied.</summary>
    public IReadOnlyList<TaskDetail> Flags =>
    [
        .. new TaskDetail?[]
        {
            Blocked ? new TaskDetail(TaskDetailKind.SourceBlocked, BlockedReason ?? "Blocked") : null,
            RemovedAtSource ? new TaskDetail(TaskDetailKind.SourceRemoved, "Removed at source") : null,
            WriteBackRefusal is { } refusal ? new TaskDetail(TaskDetailKind.SourceWriteBackRefused, $"Not completed at the source: {refusal}") : null,
            DoneHereOpenAtSource ? new TaskDetail(TaskDetailKind.SourceOpen, "Open at source") : null,
            SeveralPlanLabels ? new TaskDetail(TaskDetailKind.SourcePlanLabels, "Several plan labels") : null,
        }.Where(flag => flag is not null).Select(flag => flag!)
    ];

    /// <summary>The badge's text: the connector's name and the key, or the key
    /// alone for a connector this build does not know.</summary>
    public string Label => IsKnownConnector ? $"{ConnectorName} {DisplayKey}" : DisplayKey;
}
