namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// A repository's autonomy record (local ADR 0094 §22 and §24), everything but its level: read
/// it, check what raising it would need, propose its policy and save its protected paths. The
/// policy — limits, switches, reviewer and auto-merge — is the repository's, committed in
/// <c>.devbook/factory.json</c> and changed only through the configuration's pull request; the
/// protected paths are this person's and stay in the record. The level changes through
/// <see cref="IAutonomyLevelChanges"/> alone, and never through the file.
/// </summary>
public interface IFactoryAutonomy
{
    /// <summary>The repository's record, or <see cref="AutonomyRecord.Default"/> when none was
    /// saved — its limits, switches, reviewer and auto-merge those of the repository's last
    /// <c>.devbook/factory.json</c> read, once one was. What a raise is checked against.</summary>
    AutonomyRecord Get(string repositoryAlias);

    /// <summary>
    /// <see cref="Get"/> with the policy as this device edits it: the draft's when one is kept,
    /// else the pending pull request's, else the committed file's. What the autonomy panel shows;
    /// never what a raise is checked against.
    /// </summary>
    AutonomyRecord GetEdited(string repositoryAlias);

    /// <summary>
    /// What raising the repository to <paramref name="target"/> needs and which of it is
    /// missing, read against its default branch on GitHub: the committed ceiling for every
    /// target, and a daily budget, required pull request checks, branch protection and protected
    /// paths for Factory and Dark.
    /// </summary>
    Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Proposes the policy in the repository's <c>.devbook/factory.json</c>, through the same
    /// pull request path as an edit on the map: the configuration as this device edits it with
    /// its <c>autonomy</c> replaced, opened as a pull request or committed onto the pending one.
    /// The record is never written, and the level and the protected paths never enter the file. A
    /// value outside what devbook's factory contract allows — fewer than one agent, a share above
    /// 100% — proposes nothing and is named in <see cref="AutonomySettingsResult.Problems"/>.
    /// </summary>
    Task<AutonomySettingsResult> SavePolicyAsync(
        string repositoryAlias,
        AutonomyLimits limits,
        AutonomySwitches switches,
        AutonomyReviewer reviewer,
        bool autoMerge,
        string by,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the protected paths in the record on this device — they never enter the file. More
    /// paths, or a longer one, than the record keeps leaves it as it was and is named in
    /// <see cref="AutonomySettingsResult.Problems"/>.
    /// </summary>
    AutonomySettingsResult SaveProtectedPaths(string repositoryAlias, IReadOnlyList<string> protectedPaths, string by);
}

/// <summary>
/// The one way a repository's autonomy level changes (local ADR 0094 §24), for the Factory page's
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
