using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>Related</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RelatedHandler</c> (local ADR 0085 §6, §7).</summary>
public static class Related
{
    /// <summary>What one item already has to do with the rest of the backlog: the
    /// other items that look like the same capture, and the tasks that already carry
    /// it. A read: the Inbox never acts on a relation.</summary>
    public sealed record Query(Guid Id);
}
