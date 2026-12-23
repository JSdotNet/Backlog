using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RouteToBrain</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RouteToBrainHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RouteToBrain
{
    /// <summary>Writes an item into the person's Brain as a new note, keeping its
    /// title and body, and records that it went there — To Brain, <c>ItemTriaged</c>
    /// with the route set to the Brain, realised as a call on
    /// <see cref="IInboxBrainTarget"/> rather than an event. <paramref name="Folder"/>
    /// is the destination picked (<see cref="InboxBrainDestinationDto.Folder"/>), or
    /// null for the Brain's inbox area.</summary>
    public sealed record Command(Guid Id, string? Folder = null);

    /// <summary>An item routed To Brain, and the note it became: the note's path
    /// relative to the Brain's root (<c>_inbox/standup.md</c>) and the name of the
    /// area it is in (<c>Inbox</c>), which the toast names.</summary>
    public sealed record Response(Guid InboxItemId, string NotePath, string Area = "Inbox");
}
