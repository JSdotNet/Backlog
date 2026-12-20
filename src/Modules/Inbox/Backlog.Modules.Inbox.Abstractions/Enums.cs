namespace Backlog.Modules.Inbox.Abstractions;

/// <summary>Lifecycle state of an inbox item (<c>.devbook/domain/inbox/domain.md#inbox-status</c>).
/// "Routed" is deliberately not a member: it is <see cref="Triaged"/> with a
/// routing target on the item, and the persisted status stays <c>triaged</c>.</summary>
public enum InboxStatus
{
    Unprocessed,
    Triaged,
    Deferred,
    Archived
}

/// <summary>What a capture is, as far as the queue can tell. The slugs these map
/// to are the ones the shared <c>CaptureKindMarker</c> draws, so a kind the
/// detector produces is a kind the pane has a glyph for.</summary>
public enum ContentKind
{
    Text,
    Article,
    Link,
    YouTube,
    Image,
    Document,
    Email,
    Code,
    Voice,
    ClaudeArtifact,

    /// <summary>A note the person keeps and edits, which syncs both ways with the
    /// phone (<c>.devbook/domain/inbox/domain.md#note</c>). Never inferred from the
    /// text: an item is a note because it was created as one. Declared after the
    /// rest so no stored ordinal moves, though none is stored.</summary>
    Note,

    /// <summary>A note the phone started with a meeting recording running
    /// (<c>.devbook/domain/inbox/domain.md#meeting</c>). It syncs, edits and is
    /// triaged as a <see cref="Note"/> does, and is a meeting only because it was
    /// created as one. Appended, for the reason <see cref="Note"/> was.</summary>
    Meeting,

    /// <summary>One day's journal lines the phone wrote (local ADR 0092 §15,
    /// <c>.devbook/domain/inbox/domain.md#journal</c>). It syncs as a <see cref="Note"/>
    /// does, is never triaged and never shows in the queue: the desktop appends its
    /// lines to the Brain's day file. Appended, for the reason <see cref="Note"/> was.</summary>
    Journal
}

/// <summary>Where a triaged item was sent. <see cref="Devbook"/> is declared
/// because the domain names it and nothing routes there yet — a member the
/// store can already read is cheaper than a value it would throw on later.</summary>
public enum RoutingDomain
{
    Tasks,
    Devbook,
    Archive,

    /// <summary>To Event: the item became a Spotted knowledge event in Events
    /// (<c>.devbook/domain/inbox/features.md#route-to-event</c>). Declared last so no
    /// stored ordinal moves, though none is stored.</summary>
    Events
}
