namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>CreateGroup</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateGroupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateGroup
{
    /// <summary>A new, empty group, named uniquely among groups without regard to
    /// case and placed after them.</summary>
    public sealed record Command(string Name);
}
