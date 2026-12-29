namespace Backlog.Modules.Factory.Sequencing;

/// <summary>The person's approval of queued work a run carries (local ADR 0094 §17), in the
/// sequencer's terms: what was queued and when.</summary>
/// <param name="What">The work the click queued, in words: <c>entry</c> or <c>plan +tag</c>.</param>
/// <param name="ApprovedAt">When the person queued it.</param>
public sealed record RunQueueApproval(string What, DateTimeOffset ApprovedAt);

/// <summary>The checked-in project manager's own session, as a gate decision is held to it.</summary>
/// <param name="Provider">The provider it runs on, or null while unknown.</param>
/// <param name="Model">The model it runs on, or null while unknown.</param>
/// <param name="WorkedOnRun">Whether it is one of the sessions that worked on the run, or null
/// when the run names no session to tell it from.</param>
public sealed record ProjectManagerSession(string? Provider, string? Model, bool? WorkedOnRun);

/// <summary>
/// What the sequencer asks about a repository's project manager (local ADR 0094 §17): whether one
/// is checked in, so Personal Validation goes to it first and is held for its tick, whether a run
/// carries the person's queue approval, inside which alone it may decide a gate, and what session
/// judges it.
/// </summary>
public interface IProjectManagerGates
{
    /// <summary>The tick of the project manager checked in for <paramref name="repository"/>, or
    /// null when none is, or when its check-in says it decides no gates.</summary>
    Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default);

    /// <summary>The person's queue approval the run carries — the entry or plan request the run was
    /// started from, which <paramref name="startedAt"/> ties a plan's child run to — or null: a
    /// fixer's run, a ship block's, a later run of an entry an older request queued, or work
    /// nobody queued.</summary>
    Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default);

    /// <summary>The session of the project manager checked in for <paramref name="repository"/>,
    /// read against the sessions of the run; null when none is checked in or it cannot be read.</summary>
    Task<ProjectManagerSession?> SessionForAsync(string repository, string worktree, string runId, CancellationToken cancellationToken = default);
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

    /// <inheritdoc />
    public Task<ProjectManagerSession?> SessionForAsync(string repository, string worktree, string runId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ProjectManagerSession?>(null);
}

/// <summary>The spend a project manager's approval is checked against (local ADR 0094 §17 and §18): whether the day's token budget is spent, and whether the run's entry has spent its
/// per-item cap.</summary>
/// <param name="BudgetReached">The day's spend has reached the daily budget.</param>
/// <param name="CapReached">The run's entry has spent its per-item cap; false for a run with no
/// entry.</param>
public sealed record AgentSpendReading(bool BudgetReached, bool CapReached);

/// <summary>
/// Reads Backlog's daily token budget and per-item cap as they stand (local ADR 0094 §18), for the
/// checks a project manager's approval must pass (§17). Null where the limits cannot be read: an
/// approval is never given on a spend nobody read.
/// </summary>
public interface IAgentSpendLimits
{
    /// <summary>The spend against the budget and <paramref name="entryId"/>'s cap, or null when
    /// it cannot be read.</summary>
    Task<AgentSpendReading?> ReadAsync(Guid? entryId, CancellationToken cancellationToken = default);
}

/// <summary>No limits to read: the spend reads as unknown, so no project manager approves.</summary>
public sealed class UnreadableAgentSpendLimits : IAgentSpendLimits
{
    /// <inheritdoc />
    public Task<AgentSpendReading?> ReadAsync(Guid? entryId, CancellationToken cancellationToken = default) =>
        Task.FromResult<AgentSpendReading?>(null);
}

/// <summary>Who answers a gate through <c>decide_gate</c>.</summary>
/// <param name="ProjectManagerOf">The repository of the project manager's grant that called, or
/// null for the session recording the person's words.</param>
/// <param name="Provider">The provider that judged a project manager's decision, or null for
/// the project manager's own session's.</param>
/// <param name="Model">The model that judged it, or null for the project manager's own
/// session's.</param>
public sealed record GateDecider(string? ProjectManagerOf, string? Provider = null, string? Model = null)
{
    /// <summary>How a gate decision a project manager made inside the person's queue approval
    /// is recorded (local ADR 0094 §17).</summary>
    public const string DelegatedNote = "project manager, under your queue approval";

    /// <summary>The session, recording the person's answer given in its chat.</summary>
    public static GateDecider Session { get; } = new((string?)null);

    /// <summary>The project manager of <paramref name="repository"/>, its decision judged on
    /// <paramref name="provider"/> and <paramref name="model"/> where it names them.</summary>
    public static GateDecider ProjectManager(string repository, string? provider = null, string? model = null) =>
        new(repository, Blank(provider), Blank(model));

    /// <summary>Whether a project manager decides.</summary>
    public bool IsProjectManager => ProjectManagerOf is not null;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
