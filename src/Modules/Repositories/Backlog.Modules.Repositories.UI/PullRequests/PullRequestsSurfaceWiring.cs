using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Repositories.UI.PullRequests;

/// <summary>
/// What the pull requests surface reads from the window it is shown in that only the host can
/// answer: the window's repository scope, a repository's alias and hue, the task a pull request
/// belongs to, and the jumps to a task and to a session. One per window, filled by the host; a
/// window whose host fills nothing lists every repository's pull requests, with no task and
/// inert session links.
/// </summary>
/// <remarks>Decision: local ADR 0085 §5</remarks>
public sealed class PullRequestsSurfaceWiring
{
    /// <summary>The repositories in the window's scope, by alias; empty for all.</summary>
    public Func<IReadOnlyList<string>>? RepositoryScope { get; set; }

    /// <summary>What a repository is called here, or null for one this workspace does not
    /// know. Null leaves the pane to ask its own registry.</summary>
    public Func<string?, string?>? RepositoryAlias { get; set; }

    /// <summary>Which identity hue a repository wears, or null.</summary>
    public Func<string?, int?>? RepositoryColour { get; set; }

    /// <summary>The task a pull request belongs to, or null; with the flag set, only among the
    /// reader's own open tasks.</summary>
    public Func<PullRequestTaskSubject, bool, DeliveryRunReference?>? PullRequestTask { get; set; }

    /// <summary>Opens a task; null renders task references as inert text.</summary>
    public Func<DeliveryRunReference, Task>? OpenTask { get; set; }

    /// <summary>Opens the session list on one session, by its id; null renders session links
    /// as inert text.</summary>
    public Action<string>? OpenSession { get; set; }
}
