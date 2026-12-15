namespace Backlog.Modules.Factory.Sequencing;

/// <summary>The person's approval of queued work a run carries (local ADR 0080 §3), in the
/// sequencer's terms: what was queued and when.</summary>
/// <param name="What">The work the click queued, in words: <c>entry</c> or <c>plan +tag</c>.</param>
/// <param name="ApprovedAt">When the person queued it.</param>
public sealed record RunQueueApproval(string What, DateTimeOffset ApprovedAt);

/// <summary>
/// What the sequencer asks about a repository's project manager (local ADR 0080 §3): whether one
/// is checked in, so a gate goes to it first and is held for its tick, and whether a run carries
/// the person's queue approval, inside which alone it may decide a gate.
/// </summary>
public interface IProjectManagerGates
{
    /// <summary>The tick of the project manager checked in for <paramref name="repository"/>, or
    /// null when none is.</summary>
    Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default);

    /// <summary>The person's queue approval the run carries — the entry or plan request the run was
    /// started from, which <paramref name="startedAt"/> ties a plan's child run to — or null: a
    /// fixer's run, a ship block's, a later run of an entry an older request queued, or work
    /// nobody queued.</summary>
    Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default);
}

/// <summary>No project managers: nothing is held for one, and no run carries an approval one could
/// decide under.</summary>
public sealed class NoProjectManagerGates : IProjectManagerGates
{
    /// <inheritdoc />
    public Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
        Task.FromResult<TimeSpan?>(null);

    /// <inheritdoc />
    public Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default) =>
        Task.FromResult<RunQueueApproval?>(null);
}

/// <summary>Who answers a gate through <c>decide_gate</c>.</summary>
/// <param name="ProjectManagerOf">The repository of the project manager's grant that called, or
/// null for the session recording the person's words.</param>
public sealed record GateDecider(string? ProjectManagerOf)
{
    /// <summary>How a gate decision a project manager made inside the person's queue approval
    /// is recorded (local ADR 0080 §3).</summary>
    public const string DelegatedNote = "project manager, under your queue approval";

    /// <summary>The session, recording the person's answer given in its chat.</summary>
    public static GateDecider Session { get; } = new((string?)null);

    /// <summary>The project manager of <paramref name="repository"/>.</summary>
    public static GateDecider ProjectManager(string repository) => new(repository);

    /// <summary>Whether a project manager decides.</summary>
    public bool IsProjectManager => ProjectManagerOf is not null;
}
