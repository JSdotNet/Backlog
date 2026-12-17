using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sessions.Adapters.GitHub;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Desktop.WebHarness;

/// <summary>
/// The harness's session placement: the registered clones first, then the main
/// checkout of the worktree the harness runs from; with no main checkout, the
/// registered clones alone. The harness registers its own worktree as the clone so
/// the Devbook panels read the worktree under test; the main checkout contains every
/// other session's folder lexically, so asking it second still places them.
/// Lists the main checkout last among <see cref="IRegisteredClones"/>.
/// </summary>
/// <remarks>Decision: local ADR 0039 §8</remarks>
internal sealed class MainCheckoutSessionRepositoryResolver(
    SettingsSessionRepositoryResolver registered,
    RegisteredClone? mainCheckout) : ISessionRepositoryResolver, IRegisteredClones
{
    public string? RepositoryOf(string workingFolder) =>
        registered.RepositoryOf(workingFolder)
            ?? (mainCheckout is null ? null : RegisteredClones.RepositoryContaining(workingFolder, [mainCheckout]));

    public IReadOnlyList<RegisteredClone> List() =>
        mainCheckout is null ? registered.List() : [.. registered.List(), mainCheckout];
}
