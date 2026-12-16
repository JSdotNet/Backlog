using System.Text.Json.Nodes;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// The operation names of the delivery engine's <c>delivery.surface.lifecycle@1</c>
/// capability, spelled the way the contract spells them.
/// <para>
/// They are constants rather than literals at the call sites because the names are a
/// wire contract with something outside this repository: a flow resolves a surface by
/// matching these names against its live tool list, so a rename here is not a rename —
/// it is a surface that stops being found, silently, with the flow reporting "no
/// surface bound" as if that were the normal outcome it also is.
/// </para>
/// <para>
/// <see cref="All"/> is what a host enumerates when it registers the tools, and what a
/// test asserts against. The two operations of <c>delivery.surface.render@1</c> —
/// <c>render_diagram</c> and <c>render_markdown</c> — are deliberately absent: they are
/// a separate capability, bound separately, and a surface implementing half of one is
/// what the contract's split by operation group exists to allow.
/// </para>
/// </summary>
public static class DeliverySurfaceOperations
{
    /// <summary>Bring the run surface forward. Backlog answers with what the running
    /// application did, never with a URL — it is the application.</summary>
    public const string OpenDashboard = "open_dashboard";

    /// <summary>Begin a run, or reattach to the one already under way for this skill.</summary>
    public const string StartRun = "start_run";

    /// <summary>Record the prompt a run was started from, and each one after it.</summary>
    public const string RecordPrompt = "record_prompt";

    /// <summary>Persist the gating state a later stage reads back — the change kind,
    /// the approval decision, the resolved model.</summary>
    public const string SetRunContext = "set_run_context";

    /// <summary>Move one stage, addressed by its index in the list the run was started
    /// with.</summary>
    public const string UpdateStage = "update_stage";

    /// <summary>Close a run with its final status and summary.</summary>
    public const string FinishRun = "finish_run";

    /// <summary>The runs this worktree can account for.</summary>
    public const string ListRuns = "list_runs";

    /// <summary>One run, by id.</summary>
    public const string GetRun = "get_run";

    /// <summary>Every operation of the capability, in the order the contract lists
    /// them.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        OpenDashboard,
        StartRun,
        RecordPrompt,
        SetRunContext,
        UpdateStage,
        FinishRun,
        ListRuns,
        GetRun
    ];
}

/// <summary>
/// The status words a run may carry while this product is the one writing it.
/// <para>
/// A narrower set than <see cref="DeliveryRun.Status"/> reports, and that asymmetry is
/// the point: the reader accepts the seven spellings two dashboard generations left
/// behind because it is reporting what somebody else wrote, while a writer has no such
/// excuse. <c>completed</c> and <c>success</c> are not offered here — they are the older
/// generation's spelling of <see cref="Done"/>, and a third writer reviving them would
/// make the drift permanent rather than historical.
/// </para>
/// </summary>
public static class DeliveryRunStatuses
{
    /// <summary>Under way. The one status <see cref="DeliveryRun.InProgress"/> asks
    /// about, and the one <c>start_run</c> reattaches to.</summary>
    public const string InProgress = "in_progress";

    /// <summary>Finished, having delivered what it set out to.</summary>
    public const string Done = "done";

    /// <summary>Stopped on something the run could not get past.</summary>
    public const string Blocked = "blocked";

    /// <summary>Left deliberately unfinished for a person to pick up.</summary>
    public const string Parked = "parked";

    /// <summary>Abandoned.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>Every status a run written here may take.</summary>
    public static readonly IReadOnlyList<string> All = [InProgress, Done, Blocked, Parked, Cancelled];

    /// <summary>Whether a status is one a run may be finished with — everything but
    /// <see cref="InProgress"/>, which is where a run starts rather than where it
    /// ends.</summary>
    public static bool IsFinal(string? status) =>
        status is not null
        && All.Contains(status, StringComparer.Ordinal)
        && !string.Equals(status, InProgress, StringComparison.Ordinal);
}

/// <summary>
/// The status words a stage may carry, which are the contract's four plus the one a
/// stage starts life in.
/// </summary>
/// <remarks>
/// <see cref="Pending"/> is not in the contract's vocabulary for <c>update_stage</c>,
/// and deliberately so: it is what <c>start_run</c> writes for every stage of the list
/// it was handed, never something a caller asks for. A run's shape is its whole stage
/// list from the first write, so a surface can show what is still to come rather than
/// growing the list one stage at a time.
/// </remarks>
public static class DeliveryStageStatuses
{
    /// <summary>Not yet reached. Written by <c>start_run</c>, never requested.</summary>
    public const string Pending = "pending";

    /// <summary>Running now.</summary>
    public const string InProgress = "in_progress";

    /// <summary>Finished. Every transition to this increments the stage's done count,
    /// so a stage repeated after requested changes stays visible as repeated.</summary>
    public const string Done = "done";

    /// <summary>Stopped on something the stage could not get past.</summary>
    public const string Blocked = "blocked";

    /// <summary>Deliberately not run, with the reason in the output.</summary>
    public const string Skipped = "skipped";

    /// <summary>The four a caller may ask for. <see cref="Pending"/> is not among
    /// them.</summary>
    public static readonly IReadOnlyList<string> Requestable = [InProgress, Done, Blocked, Skipped];
}

/// <summary>
/// What started a run, in the words <c>start_run</c>'s <c>trigger</c> takes.
/// <para>
/// A run that sends neither reads as <see cref="Attended"/>, which is the contract's
/// default rather than a guess: before the argument existed every run was one a person
/// started.
/// </para>
/// </summary>
public static class DeliveryRunTriggers
{
    /// <summary>A person started the run.</summary>
    public const string Attended = "attended";

    /// <summary>A schedule fired the run, unattended.</summary>
    public const string Scheduled = "scheduled";

    /// <summary>Every trigger the contract names.</summary>
    public static readonly IReadOnlyList<string> All = [Attended, Scheduled];
}

/// <summary>
/// One chapter's verdict inside a <see cref="DeliverySyncUnitVerdict"/>, as a devbook
/// sweep's <c>devbook-sync-report</c> block states it.
/// </summary>
/// <param name="Chapter">The chapter's id — its file path from the repository root and,
/// for a heading, <c>#anchor</c>.</param>
/// <param name="Verdict">The drift verdict, verbatim: <c>aligned</c>,
/// <c>code-ahead</c>, <c>spec-ahead</c>, <c>conflict</c> or <c>unresolved</c>.</param>
/// <param name="Evidence">The one line the sweep gave for it.</param>
public sealed record DeliverySyncChapterVerdict(string Chapter, string? Verdict, string? Evidence);

/// <summary>
/// One sync unit's row of a devbook sweep's report, passed to <c>finish_run</c> as one of
/// its <c>verdicts</c> and kept verbatim — the sweep that writes the block owns its shape,
/// so every value is carried as a string rather than mapped onto members this product
/// would be deciding the meaning of.
/// </summary>
/// <param name="Unit">The unit's root chapter id.</param>
/// <param name="Kind">The unit's kind: <c>aggregate</c>, <c>feature</c>, ….</param>
/// <param name="Sync">Its effective sync direction.</param>
/// <param name="SyncFrom">The block that direction came from, or null for the
/// default.</param>
/// <param name="Verdict">The unit's rolled-up verdict.</param>
/// <param name="Action">What the sweep did about it: <c>pr</c>, <c>issue</c>,
/// <c>skipped</c>, ….</param>
/// <param name="Link">The pull request or drift issue the action produced, or
/// null.</param>
/// <param name="Chapters">Every chapter of the unit with its own verdict.</param>
public sealed record DeliverySyncUnitVerdict(
    string Unit,
    string? Kind,
    string? Sync,
    string? SyncFrom,
    string? Verdict,
    string? Action,
    string? Link,
    IReadOnlyList<DeliverySyncChapterVerdict> Chapters);

/// <summary>One link a stage recorded — a started application, a review target, a pull
/// request. The shape both dashboard generations wrote, which is what makes a link
/// written here render beside one that was imported.</summary>
/// <param name="Label">The short name a button carries.</param>
/// <param name="Url">Where it points.</param>
/// <param name="Description">What a reader is being sent to, where the label alone does
/// not say.</param>
public sealed record DeliveryStageLink(string? Label, string? Url, string? Description);

/// <summary>One scenario a validation stage exercised.</summary>
/// <param name="Name">What was tested.</param>
/// <param name="Status">One of <c>pass</c>, <c>fail</c>, <c>flaky</c> — carried
/// verbatim, because this is evidence rather than a decision this product makes.</param>
/// <param name="Notes">What happened.</param>
/// <param name="Evidence">Paths to screenshots, traces and captures, relative to the
/// worktree the run belongs to.</param>
public sealed record DeliveryScenario(string Name, string Status, string? Notes, IReadOnlyList<string>? Evidence);

/// <summary>
/// One part of a scenario page a verify stage ran (BL2 of the scenario-pages plan),
/// as the engine read it from the page's <c>run.json</c>.
/// </summary>
/// <param name="Stem">The scenario page's stem: its file name without <c>.md</c>.</param>
/// <param name="Part">The part's anchor.</param>
/// <param name="Outcome"><c>passed</c>, <c>failed</c> or <c>not-run</c> — carried
/// verbatim, for the reason <see cref="DeliveryScenario.Status"/> is.</param>
/// <param name="RunAt">The run's <c>ranAt</c>, as the engine sent it.</param>
public sealed record DeliveryScenarioEvidence(string? Stem, string? Part, string? Outcome, string? RunAt);

/// <summary>What a run's log and trace monitoring found while a stage ran.</summary>
/// <param name="Summary">The monitoring verdict in a line.</param>
/// <param name="Findings">Anything the monitoring wants read, one entry each.</param>
public sealed record DeliveryMonitoring(string? Summary, IReadOnlyList<string>? Findings);

/// <summary>What <c>start_run</c> answers with.</summary>
/// <param name="RunId">The run to address every later call to.</param>
/// <param name="Resumed">True when this reattached to a run already under way for the
/// same skill in the same worktree. A caller that sees it continues from the first stage
/// that is not done rather than starting over.</param>
/// <param name="SessionTitle">What this session could usefully be renamed to, or null
/// when nothing has been written yet and the host's own title is the better name.</param>
public sealed record DeliveryRunStarted(string RunId, bool Resumed, string? SessionTitle);

/// <summary>What <c>update_stage</c> answers with.</summary>
/// <param name="RunId">The run the stage belongs to.</param>
/// <param name="StageIndex">The stage that moved.</param>
/// <param name="Status">Where it moved to.</param>
/// <param name="DoneCount">How many times this stage has now reached done.</param>
/// <param name="SessionTitle">On the same terms as
/// <see cref="DeliveryRunStarted.SessionTitle"/>.</param>
public sealed record DeliveryStageUpdated(string RunId, int StageIndex, string Status, int DoneCount, string? SessionTitle);

/// <summary>
/// Whether the surface is there for the person to open.
/// <para>
/// <strong>The order of these members is meaningful</strong> and a reordering is a
/// behaviour change: a host with more than one window open asks each of them and keeps
/// the best answer by comparing members, because one window offering the pane is the
/// pane being available whatever a second window was doing.
/// </para>
/// </summary>
public enum DeliverySurfaceActivation
{
    /// <summary>Nothing was listening — the application is running without a shell
    /// attached, which is the ordinary state of a host that composed the port but has
    /// not opened a window.</summary>
    Unattached,

    /// <summary>A shell answered, but the Sessions area is switched off in this
    /// person's settings, so there is no pane to open.</summary>
    Disabled,

    /// <summary>A window is open and offers the Sessions pane. Whether it is on
    /// screen is the person's choice: nothing but their own click navigates.</summary>
    Available
}

/// <summary>What <c>open_dashboard</c> answers with: whether the running application
/// offers the surface, and no URL. Backlog is not a page somebody opens — it is the
/// application the caller is already talking to — and it never changes what a window
/// shows on a caller's behalf, so the honest answer is whether the pane is there.</summary>
/// <param name="Activation">What the application offers.</param>
/// <param name="Answer">The same thing in a sentence, for a caller that reports it to a
/// person rather than branching on it.</param>
public sealed record DeliverySurfaceOpened(DeliverySurfaceActivation Activation, string Answer);

/// <summary>
/// The shell's side of <c>open_dashboard</c>: whatever is showing the application can
/// be asked whether it offers the Sessions pane.
/// <para>
/// Asking never navigates. A run calls <c>open_dashboard</c> when it starts, which is
/// whenever an agent decides to, and a window that jumped to the Sessions pane on that
/// cue would pull the person off whatever they were doing. What a window shows changes
/// only on the person's own action.
/// </para>
/// <para>
/// A port in this context rather than a general "surface" service, because this context
/// is the one asking and the set of answers is this context's: attached or not, gated off
/// or not. The surfaces themselves stay the Shell's own business and stay internal to it.
/// </para>
/// <para>
/// Asynchronous because of where the call comes from. A tool call arrives on a request
/// thread with no connection to the renderer's synchronisation context, and touching
/// component state from there is the race Blazor's <c>InvokeAsync</c> exists to close.
/// The shell's implementation marshals; the caller waits for the answer, which is the
/// answer it has to give back.
/// </para>
/// </summary>
public interface ISessionsSurfaceActivator
{
    /// <summary>Say whether the Sessions pane is available, without showing it.</summary>
    Task<DeliverySurfaceActivation> ActivateAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The delivery engine's <c>delivery.surface.lifecycle@1</c> capability, as this
/// product implements it.
/// <para>
/// The counterpart of <see cref="IDeliveryRunSource"/>, and the first thing in this
/// context that writes: until now every run the pane showed was one another tool left
/// in the profile, and this is what lets a run be recorded here in the first place.
/// What it writes is deliberately the same shape the reader already reads, so a run
/// driven live through these operations and one imported from a dashboard's folder are
/// the same kind of row, told apart only by which folder wrote them.
/// </para>
/// <para>
/// Every operation is scoped to a worktree. The engine's own decision is that a surface
/// never infers scope from a process's working directory — the process serving this is
/// the application's, not the session's, and one clone's worktrees share a repository
/// while having as many directories. So the caller states the folder its run is about,
/// and <see cref="DeliveryRunWorktrees.KeyOf"/> turns it into the key the runs are filed
/// under.
/// </para>
/// </summary>
public interface IDeliverySurfaceLifecycle
{
    /// <summary><c>open_dashboard</c>.</summary>
    Task<DeliverySurfaceOpened> OpenDashboardAsync(CancellationToken cancellationToken = default);

    /// <summary><c>start_run</c>. Reattaches to a run already under way for
    /// <paramref name="skillId"/> in <paramref name="worktree"/> rather than starting a
    /// second one beside it.</summary>
    /// <param name="worktree">The full path of the worktree the run is about.</param>
    /// <param name="skillId">The skill that owns the run, such as <c>flow-code</c>.</param>
    /// <param name="title">What to call the run.</param>
    /// <param name="stages">Every stage the run intends to pass, in order. The whole
    /// list is written at once and addressed by index afterwards.</param>
    /// <param name="changeKind">Where the caller already knows it.</param>
    /// <param name="sessionId">The agent session driving the run — Claude's
    /// <c>${CLAUDE_SESSION_ID}</c> — or null from a caller that does not send one. Written
    /// into the run's <c>sessionIds</c>, which a resumed run appends to, so the Sessions
    /// pane attaches the run to the sessions that drove it by identity rather than by
    /// worktree and overlapping time.</param>
    /// <param name="trigger">What started the run — see <see cref="DeliveryRunTriggers"/>
    /// — or null, which reads as attended. Written when the run begins and never by a
    /// reattach: a session picking a scheduled run back up does not make it
    /// attended.</param>
    /// <param name="schedule">The catalog name of the schedule that fired the run.</param>
    /// <param name="repository">The repository the run works in, as
    /// <c>owner/name</c>.</param>
    /// <returns>The run started or reattached, or the refusal of a delivery-run rule — a
    /// trigger <see cref="DeliveryRunTriggers"/> does not name — as an <see cref="Error"/>
    /// whose code is the rule id (local ADR 0079 §3).</returns>
    Task<Result<DeliveryRunStarted>> StartRunAsync(
        string worktree,
        string skillId,
        string title,
        IReadOnlyList<string> stages,
        string? changeKind = null,
        string? sessionId = null,
        string? trigger = null,
        string? schedule = null,
        string? repository = null,
        CancellationToken cancellationToken = default);

    /// <summary><c>record_prompt</c>. The first prompt recorded also becomes the run's
    /// <c>originalPrompt</c>, which is where the plan-item marker is read from.</summary>
    Task RecordPromptAsync(
        string worktree,
        string runId,
        string prompt,
        string? kind = null,
        string? label = null,
        CancellationToken cancellationToken = default);

    /// <summary><c>set_run_context</c>. Every argument is optional and an absent one
    /// leaves what was there — this is called repeatedly through a run, once per fact
    /// as it becomes known.</summary>
    /// <param name="runContext">The Reporting Contract's run context — the resolved
    /// phase map, the tracker, the policy, the gates and where each came from — kept
    /// at the run's root under <c>runContext</c>, verbatim. A later one merges one
    /// level deep: each key it names replaces that key whole and every key it does not
    /// name stays, which is how the collector merges it too. Typed as an object so a
    /// caller cannot hand this port anything else; the wire's refusal of a non-object
    /// is the MCP tool's, the one layer that sees the JSON kind.</param>
    Task SetRunContextAsync(
        string worktree,
        string runId,
        string? changeKind = null,
        string? approval = null,
        string? approvalNote = null,
        string? model = null,
        JsonObject? runContext = null,
        CancellationToken cancellationToken = default);

    /// <summary><c>update_stage</c>, addressing the stage by its index in the list the
    /// run was started with.</summary>
    /// <param name="execution">How the stage ran — inline or delegated, to which agent,
    /// runner or skill, on which model and effort, and one row per delegated run — kept
    /// on that stage under <c>execution</c>, verbatim. Replaced whole by the next one
    /// rather than merged: it describes a pass of the stage, and a re-run delegated
    /// differently is a different pass. A call without one keeps what was there.</param>
    /// <param name="evidence">The scenario page parts the stage ran, one per part —
    /// optional and additive, so a caller that sends none keeps what an earlier call
    /// recorded, and an empty list says the stage ran none.</param>
    /// <returns>The stage moved, or the refusal of a delivery-run rule — an index outside
    /// the list the run began with — as an <see cref="Error"/> whose code is the rule id.
    /// A status outside <see cref="DeliveryStageStatuses.Requestable"/> is an argument no
    /// caller should send, and stays an <see cref="ArgumentException"/>.</returns>
    Task<Result<DeliveryStageUpdated>> UpdateStageAsync(
        string worktree,
        string runId,
        int stageIndex,
        string status,
        string? output = null,
        IReadOnlyList<DeliveryStageLink>? links = null,
        IReadOnlyList<DeliveryScenario>? scenarios = null,
        DeliveryMonitoring? monitoring = null,
        JsonObject? execution = null,
        IReadOnlyList<DeliveryScenarioEvidence>? evidence = null,
        CancellationToken cancellationToken = default);

    /// <summary><c>finish_run</c>.</summary>
    /// <param name="verdicts">A devbook sweep's verdict rows, kept on the run verbatim
    /// and, where the host keeps chapter verdicts, recorded as the latest verdict of
    /// every chapter they name. Null or empty for a run that verified nothing.</param>
    /// <param name="quality">The run's Quality Facts as their totals — review rounds,
    /// blockers, escaped defects — kept at the run's root under <c>quality</c>,
    /// verbatim, and replacing an earlier one whole. Null keeps what was there.</param>
    /// <returns>Ok once the run is closed, or the refusal of a delivery-run rule — a status a
    /// run cannot finish on — as an <see cref="Error"/> whose code is the rule id.</returns>
    Task<Result> FinishRunAsync(
        string worktree,
        string runId,
        string status,
        string? summary = null,
        IReadOnlyList<DeliverySyncUnitVerdict>? verdicts = null,
        JsonObject? quality = null,
        CancellationToken cancellationToken = default);

    /// <summary><c>list_runs</c> — the runs filed under one worktree, most recently
    /// updated first.</summary>
    Task<IReadOnlyList<DeliveryRun>> ListRunsAsync(string worktree, CancellationToken cancellationToken = default);

    /// <summary><c>get_run</c> — one run, or null where this worktree has no such
    /// run.</summary>
    Task<DeliveryRun?> GetRunAsync(string worktree, string runId, CancellationToken cancellationToken = default);
}
