namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>What a proposed dependency waits on: another item of the same
/// batch, or a task already in the backlog.</summary>
public enum DependencyTargetKind
{
    /// <summary>Another item routed in the same batch.</summary>
    Item,

    /// <summary>An open task the backlog already holds.</summary>
    Task
}

/// <summary>
/// How sure the Inbox is of a dependency it proposes. <see cref="Stated"/>,
/// where the item's own text names the other thing — its link, its title, its
/// issue — is always proposed, and is the one tier built. A guess from similar
/// wording would be a tier below it, and is not built.
/// What else the Inbox notices about the order — two items in the same list or
/// repository, the order they were captured in, one that reads like setup — is
/// not a dependency at all but an <see cref="OrderingHint"/>: said, never
/// written as an <c>after:</c> token, and never part of the order or of a loop.
/// </summary>
public enum DependencyTier
{
    /// <summary>The item's text names the thing it waits on.</summary>
    Stated,
}

/// <summary>The thing a proposed dependency waits on, as the panel names it and as the route writes it.</summary>
/// <param name="Kind">An item of the batch, or a task in the backlog.</param>
/// <param name="Id">The item's id, or the task's.</param>
/// <param name="Title">What the panel calls it: "<c>A</c> after <c>Title</c>".</param>
/// <param name="After">For a task, the value its <c>after:</c> token is written with — see <see cref="ForTask"/>.
/// Null for an item: which of its entries the token names is only known once the document is written.</param>
public sealed record DependencyTarget(
    DependencyTargetKind Kind,
    Guid Id,
    string Title,
    string? After = null)
{
    public static DependencyTarget ForItem(Guid id, string title) => new(DependencyTargetKind.Item, id, title);

    /// <summary>
    /// A task as a target, its <c>after:</c> value being the <c>id:</c> an Inbox batch imported it under — the item's
    /// guid, or <c>guid/repo</c> — and otherwise the task's own id. Only the Inbox's shape is unique by construction:
    /// a hand-written slug two plans carry is ambiguous, and Tasks leaves it unresolved (local ADR 0007).
    /// </summary>
    public static DependencyTarget ForTask(InboxTaskReferenceDto task)
    {
        ArgumentNullException.ThrowIfNull(task);

        var imported = task.ImportItemId?.Trim();

        return new(
            DependencyTargetKind.Task,
            task.Id,
            task.Title,
            IsInboxImportId(imported) ? imported! : task.Id.ToString("D"));
    }

    /// <summary>Whether an imported <c>id:</c> is one an Inbox batch wrote: a
    /// guid in <c>D</c> format, alone or followed by <c>/</c> and a repository.</summary>
    private static bool IsInboxImportId(string? importItemId)
    {
        const int GuidLength = 36;

        if (importItemId is null || importItemId.Length < GuidLength) return false;
        if (!Guid.TryParseExact(importItemId.AsSpan(0, GuidLength), "D", out _)) return false;

        return importItemId.Length == GuidLength || (importItemId[GuidLength] == '/' && importItemId.Length > GuidLength + 1);
    }
}

/// <summary>
/// One dependency the Inbox can see between an item it is about to route and something else:
/// <paramref name="From"/> should come after <paramref name="To"/>. A proposal only, stored nowhere
/// (.devbook/domain/inbox/domain.md#dependency-tier).
/// </summary>
/// <param name="From">The batch item that waits.</param>
/// <param name="To">What it waits on.</param>
/// <param name="Reason">The text in <paramref name="From"/>'s title or notes that named <paramref name="To"/>, exactly as written.</param>
/// <param name="Tier">How sure the proposal is.</param>
public sealed record ProposedDependency(
    Guid From,
    DependencyTarget To,
    string Reason,
    DependencyTier Tier = DependencyTier.Stated);

/// <summary>What an <see cref="OrderingHint"/> noticed about some of a batch's
/// items.</summary>
public enum OrderingHintKind
{
    /// <summary>They are filed in the same list.</summary>
    SameList,

    /// <summary>They go to the same repository.</summary>
    SameRepository,

    /// <summary>They were captured in another order than the one proposed.</summary>
    CaptureOrder,

    /// <summary>It reads like setup — set up, install, configure, scaffold… —
    /// and is not ahead of the rest.</summary>
    SetupFirst,

    /// <summary>They are the same capture: the same link, or nearly the same
    /// title. The one hint the panel can act on, as a merge the person turns on.</summary>
    Duplicate
}

/// <summary>
/// Something the Inbox noticed about the order a batch could go in, said and nothing more. A type apart from
/// <see cref="ProposedDependency"/> so it can never become an <c>after:</c> token or an edge of
/// <see cref="InboxBatchOrder"/>; only <see cref="OrderingHintKind.Duplicate"/> acts, through <see cref="InboxBatchRouteChoicesDto.Merges"/>.
/// </summary>
/// <param name="Kind">What was noticed.</param>
/// <param name="Items">The items it is about, in the order the hint means — the batch's, or for
/// <see cref="OrderingHintKind.CaptureOrder"/> the capture order. For a duplicate the first is the one a merge keeps.</param>
/// <param name="Reason">What the panel says: "Same list: Reading", "Captured in another order".</param>
public sealed record OrderingHint(
    OrderingHintKind Kind,
    IReadOnlyList<Guid> Items,
    string Reason);

/// <summary>One item of a proposed batch, as the panel lists it.</summary>
/// <param name="RepoIds">The repositories the item is assigned today, which the
/// panel offers as the starting choice.</param>
public sealed record InboxBatchProposalItemDto(
    Guid Id,
    string Title,
    IReadOnlyList<string> RepoIds);

/// <summary>
/// What routing a batch would do, asked before it is done (.devbook/domain/inbox/features.md#before-you-route).
/// </summary>
/// <param name="PlanTag">The batch's plan tag, sigil included — minted here and handed back on the route.</param>
/// <param name="Items">The routable items, in the order asked.</param>
/// <param name="Dependencies">Every stated dependency, grouped by the item that waits, in the order asked.</param>
/// <param name="Refused">The items that cannot be routed — gone, already routed, archived — each with the reason, in the order asked.</param>
/// <param name="Deferred">For a list, how many of its items are deferred and so stay behind; null for a selection.</param>
public sealed record InboxBatchProposalDto(
    string PlanTag,
    IReadOnlyList<InboxBatchProposalItemDto> Items,
    IReadOnlyList<ProposedDependency> Dependencies,
    IReadOnlyList<InboxBatchFailureDto> Refused,
    int? Deferred = null)
{
    /// <summary>The ordering hints — tier two, said and never written. Empty
    /// for a batch of fewer than two items. A member rather than a positional
    /// parameter so every caller that builds a proposal without hints builds it
    /// as it always did.</summary>
    public IReadOnlyList<OrderingHint> Hints { get; init; } = [];
}

/// <summary>
/// What the person decided in the panel before the batch goes (.devbook/domain/inbox/features.md#before-you-route).
/// Every part is optional: a batch routed without them goes as its items stand.
/// </summary>
/// <param name="PlanTag">The tag the proposal minted, sigil included. Null mints a new one.</param>
/// <param name="Repositories">Per item, the repositories to route it to instead of its own; an item not named keeps
/// its own, and an empty list is one entry with no repository.</param>
/// <param name="Dependencies">The dependencies left on. Checked again for a loop before anything is sent.</param>
/// <param name="Merges">The duplicate merges turned on: per kept item, the items that are the same capture. The kept
/// item is routed; the others are not sent, and are archived as duplicates of it once it is routed.</param>
public sealed record InboxBatchRouteChoicesDto(
    string? PlanTag = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<string>>? Repositories = null,
    IReadOnlyList<ProposedDependency>? Dependencies = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>? Merges = null);
