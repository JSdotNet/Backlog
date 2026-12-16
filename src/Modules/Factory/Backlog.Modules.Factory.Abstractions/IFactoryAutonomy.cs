namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// A repository's autonomy record (local ADR 0081 §1 and §3), everything but its level: read
/// it, check what raising it would need, and save its limits, switches, reviewer, auto-merge
/// and protected paths. The level changes through <see cref="IAutonomyLevelChanges"/> alone.
/// </summary>
public interface IFactoryAutonomy
{
    /// <summary>The repository's record, or <see cref="AutonomyRecord.Default"/> when none was
    /// saved — its limits, switches, reviewer and auto-merge those of the repository's last
    /// <c>.devbook/factory.json</c> read, once one was.</summary>
    AutonomyRecord Get(string repositoryAlias);

    /// <summary>
    /// What raising the repository to <paramref name="target"/> needs and which of it is
    /// missing, read against its default branch on GitHub: the committed ceiling for every
    /// target, and a daily budget, required pull request checks, branch protection and protected
    /// paths for Factory and Dark.
    /// </summary>
    Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves everything but the level. A value outside what devbook's factory contract allows —
    /// fewer than one agent, a share above 100% — keeps the record as it was and is named in
    /// <see cref="AutonomySettingsResult.Problems"/>.
    /// </summary>
    AutonomySettingsResult SaveSettings(
        string repositoryAlias,
        AutonomyLimits limits,
        AutonomySwitches switches,
        AutonomyReviewer reviewer,
        bool autoMerge,
        IReadOnlyList<string> protectedPaths,
        string by);
}

/// <summary>
/// The one way a repository's autonomy level changes (local ADR 0081 §3), for the Factory page's
/// level control to call on the person's click. No MCP tool, import or sync pull may depend on
/// it — an architecture test holds every MCP tool's source to that.
/// </summary>
public interface IAutonomyLevelChanges
{
    /// <summary>
    /// Raises the level one step. Refused, without asking anything, at Dark or while a
    /// precondition of the next level is missing. Otherwise asks for Windows Hello every time
    /// — never answered from a remembered confirmation — and writes only when the person
    /// confirms. A run already in flight keeps the level it started with; the next run takes
    /// the new one.
    /// </summary>
    Task<AutonomyChangeResult> RaiseAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lowers the level to <paramref name="target"/>, any level below the current one, with no
    /// confirmation. A run in flight takes it at its next gate.
    /// </summary>
    AutonomyChangeResult Lower(string repositoryAlias, AutonomyLevel target, string by);
}
