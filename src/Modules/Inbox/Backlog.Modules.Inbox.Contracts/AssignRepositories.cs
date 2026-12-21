namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>AssignRepositories</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>AssignRepositoriesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AssignRepositories
{
    /// <summary>Replaces the repositories the item will route to. Registry ids as
    /// the settings store hands them out; nothing here resolves a name.</summary>
    public sealed record Command(Guid Id, IReadOnlyList<string> RepoIds);
}
