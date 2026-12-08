using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Backlog.SharedKernel.Domain;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// One orchestrated delivery run — a <c>flow-*</c> or <c>orch-*</c> skill driven
/// through a dashboard — as the dashboard's own run file records it.
/// <para>
/// A <em>delivery</em> run, with the adjective, because this context already has a
/// run: <see cref="AgentActivityRun"/> is a stretch of transcript in which an agent was
/// producing, derived from the transcript by this product. This one is the other way
/// round — a record another tool wrote about a piece of work it was tracking, with a
/// title, stages and a status the tool assigned. The two share a word and nothing
/// else, so the word alone is not allowed to name either.
/// </para>
/// <para>
/// Every value is carried as the file states it. Statuses are strings rather than an
/// enum because two dashboard generations wrote seven spellings between them —
/// <c>done</c> and <c>completed</c>, <c>in_progress</c>, <c>blocked</c>, <c>parked</c>
/// — and a reader mapping them to five members would be deciding what a writer meant
/// rather than reporting what it wrote; a surface that needs a chip normalises at the
/// last moment, where a new spelling degrades to a plain label rather than to a
/// dropped row.
/// </para>
/// </summary>
/// <param name="Id">The dashboard's own run id, unique within a worktree's folder.</param>
/// <param name="Dashboard">Which dashboard wrote it — the folder name under the
/// profile: <c>orch-dashboard</c> or <c>delivery-surface-dashboard</c> for a run
/// imported from one of those servers, <c>backlog</c> for one this product recorded
/// itself through <see cref="IDeliverySurfaceLifecycle"/>. The shape is the same
/// either way; this is the only thing that tells them apart, and it is provenance
/// rather than a difference in kind.</param>
/// <param name="Worktree">
/// The dashboard's key for the worktree the run belonged to: the folder's leaf plus
/// eight hex characters of a hash of the whole path, exactly as the state folder is
/// named — see <see cref="DeliveryRunWorktrees"/>, which derives the same key from a
/// session's folder so the two can be matched. The path itself is not recoverable
/// from the key, so <see cref="WorktreeName"/> is what to show.
/// </param>
/// <param name="WorktreeName">The worktree's leaf, which for this product is the name
/// a session row also shows as its title.</param>
/// <param name="EnvironmentId">ADR 0005's machine id, stamped by the source: a run
/// file found here was written here, the same way a transcript was.</param>
/// <param name="Environment">What that machine is called.</param>
/// <param name="SkillId">The skill that owned the run.</param>
/// <param name="Title">What the run was called.</param>
/// <param name="Status">The dashboard's status word, verbatim.</param>
/// <param name="ChangeKind">What kind of change the run decided it was making, where
/// it recorded one.</param>
/// <param name="References">The work this run is linked to, in the order a reader
/// asks: what it was for, then what it produced. Deduplicated, and empty where the
/// file recorded nothing.</param>
/// <param name="StartedAt">Null where the file does not date its own start.</param>
/// <param name="UpdatedAt">Always known — at worst the file's own timestamp.</param>
/// <param name="Stages">In the order the dashboard tracked them.</param>
/// <param name="TokenUsage">Null where the file carries none: an older generation of
/// the dashboard wrote no usage at all.</param>
/// <param name="Context">The owner session's context gauge, where sampled.</param>
/// <param name="InsightsByCategory">Tool activity summed per category, largest first.</param>
/// <param name="InsightsByServer">The MCP-tool share of the same activity summed per
/// server, largest first; a built-in tool has no server and is not in here.</param>
public sealed record DeliveryRun(
    string Id,
    string Dashboard,
    string Worktree,
    string WorktreeName,
    string EnvironmentId,
    string Environment,
    string SkillId,
    string Title,
    string Status,
    string? ChangeKind,
    IReadOnlyList<DeliveryRunReference> References,
    DateTimeOffset? StartedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DeliveryRunStage> Stages,
    DeliveryRunTokenUsage? TokenUsage,
    DeliveryRunContext? Context,
    IReadOnlyList<DeliveryRunInsightGroup> InsightsByCategory,
    IReadOnlyList<DeliveryRunInsightGroup> InsightsByServer) : IEntity
{
    /// <summary>Whether the dashboard still considered this run under way when it last
    /// wrote the file. The one status question a surface asks often enough to deserve
    /// a single spelling here rather than a string comparison in every caller.</summary>
    public bool InProgress => string.Equals(Status, "in_progress", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The agent sessions that drove the run, as the run file's <c>sessionIds</c> names
    /// them — the one that started it and any that picked it up — or empty where the
    /// writer did not record any: every dashboard before the surface took a session id.
    /// Where it names one, the run joins that session by identity; where it names none,
    /// by worktree and overlapping time.
    /// </summary>
    public IReadOnlyList<string> SessionIds { get; init; } = [];

    /// <summary>
    /// What started the run — <see cref="DeliveryRunTriggers.Attended"/> or
    /// <see cref="DeliveryRunTriggers.Scheduled"/> — verbatim, or null where the writer
    /// did not say: every run before the surface took a trigger. Null reads as attended,
    /// which is the contract's own default.
    /// </summary>
    public string? Trigger { get; init; }

    /// <summary>The catalog name of the schedule that fired the run, such as
    /// <c>devbook-pull-sweep</c>, or null for a run no schedule fired.</summary>
    public string? Schedule { get; init; }

    /// <summary>
    /// The repository the run worked in, as <c>owner/name</c>, where the caller said —
    /// a scheduled run always does. Stated rather than inferred, which is what lets a
    /// scheduled run be placed: every scheduled run cuts a worktree of its own, so its
    /// worktree key names a folder nobody will open twice.
    /// </summary>
    public string? Repository { get; init; }

    /// <summary>
    /// The sync verdicts a devbook sweep closed the run with — the <c>units</c> rows of
    /// its <c>devbook-sync-report</c> block, as it sent them — or empty for every run
    /// that verified nothing.
    /// </summary>
    public IReadOnlyList<DeliverySyncUnitVerdict> Verdicts { get; init; } = [];

    /// <summary>
    /// The run context the Reporting Contract sends through <c>set_run_context</c> — the
    /// resolved phase map, the tracker, the policy, the gates and where each came from —
    /// the object verbatim, as JSON text, or null where the run file holds none.
    /// <para>
    /// Text rather than a JSON node so a run stays a value: two reads of one file are
    /// equal, which a node, compared by reference, would never be. This product keeps
    /// the object for a reader and interprets none of it, so text loses nothing.
    /// </para>
    /// </summary>
    public string? RunContext { get; init; }

    /// <summary>
    /// The run's cumulative Quality Facts — review rounds, blockers per round, escaped
    /// defects — as <c>finish_run</c> or <c>runContext.quality</c> stated them, or null
    /// where the run file holds neither: every run from before the delivery phases sent
    /// them. Where it is null, a reader falls back to the stages' own counts.
    /// </summary>
    public DeliveryQualityFacts? Quality { get; init; }

    /// <summary>
    /// The run's Personal Validation decision as the run file's <c>approval</c> holds it,
    /// or null where it holds none yet. What an orchestrator reads back to act on a gate
    /// answered from a notification.
    /// </summary>
    public DeliveryRunApproval? Approval { get; init; }

    /// <summary>
    /// A delivery run counts as fired by a schedule only when its trigger says
    /// <c>scheduled</c>; a run that names no trigger reads as attended
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079).
    /// <see cref="Scheduled"/> asks it.
    /// </summary>
    public static readonly Guard<string?> ARunThatNamesNoTriggerWasAttended =
        Rule.Guard<string?>(
            "sessions.session-log.a-run-that-names-no-trigger-was-attended",
            trigger => string.Equals(trigger, DeliveryRunTriggers.Scheduled, StringComparison.OrdinalIgnoreCase),
            trigger => trigger is null ? "The run names no trigger, so a person started it." : $"'{trigger}' is not a schedule firing.");

    /// <summary>Whether a schedule fired the run rather than a person.</summary>
    public bool Scheduled => ARunThatNamesNoTriggerWasAttended.Check(Trigger);

    /// <summary>
    /// Every dashboard that reported this run, the one whose file is the record
    /// first. One entry for a run one surface recorded; two or more once
    /// <see cref="DeliveryRunMerging"/> has folded a flow's reports to every surface
    /// it was bound to into one run. Provenance beside <see cref="Dashboard"/>, which
    /// stays the record's name so that every key and every line built on it holds.
    /// <para>
    /// Computed from <see cref="Dashboard"/> until set, not initialised from it: an
    /// initialiser runs once, at construction, and a <c>with</c> that renames the
    /// dashboard would carry the old name here — which is how the first draft of this
    /// property failed its own test.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> Surfaces
    {
        get => _surfaces ?? [Dashboard];
        init => _surfaces = value;
    }

    private readonly IReadOnlyList<string>? _surfaces;

    /// <summary>
    /// Every id the surfaces filed this run under, the record's <see cref="Id"/> first
    /// and then each folded partner's, in the order of <see cref="Surfaces"/>. A
    /// surface's id means nothing to another surface, so a surface asked for its own
    /// run by its own id finds it here after the fold made another file the record.
    /// Computed from <see cref="Id"/> until set, for the reason <see cref="Surfaces"/>
    /// gives.
    /// </summary>
    public IReadOnlyList<string> RunIds
    {
        get => _runIds ?? [Id];
        init => _runIds = value;
    }

    private readonly IReadOnlyList<string>? _runIds;
}

/// <summary>
/// A run's Personal Validation decision, as the run file's <c>approval</c> records it
/// (<c>.devbook/domain/notifications/features.md#asking-from-the-contexts</c>).
/// </summary>
/// <param name="Decision"><c>pending</c>, <c>approved</c> or <c>rejected</c>, verbatim, or
/// null where only a note was recorded.</param>
/// <param name="Note">The note recorded with it: the person's words for Revise and Approve +
/// follow-up, a fixed note for Approve and Reject.</param>
/// <param name="DecidedAt">When it was decided, where recorded.</param>
/// <param name="Choice">Which answer the notification gave — the choice ids of
/// <see cref="SessionNotificationSubjects"/>: <c>approve</c>, <c>approve-follow-up</c>,
/// <c>revise</c> or <c>reject</c> — or null for a decision taken at the desktop. An open
/// answer to a question an older build asked records as <c>revise</c>.</param>
/// <param name="FollowUpEntryId">The follow-up entry an Approve + follow-up filed, or
/// null.</param>
public sealed record DeliveryRunApproval(
    string? Decision,
    string? Note,
    DateTimeOffset? DecidedAt,
    string? Choice = null,
    Guid? FollowUpEntryId = null);

/// <summary>What a run is linked to.</summary>
public enum DeliveryRunReferenceKind
{
    /// <summary>A Backlog entry — this product's own work item, named by a marker in
    /// the prompt the run was started from, or by the entry that linked its
    /// session.</summary>
    Task,

    /// <summary>A tracker issue the run was working.</summary>
    Issue,

    /// <summary>A pull request the run opened or updated.</summary>
    PullRequest
}

/// <summary>
/// One piece of work a run is linked to: the item it was for, or the pull request it
/// produced.
/// <para>
/// A list rather than the single tracker item the dashboard's own field holds, because
/// a run has more than one link and they are not the same link: it is started from an
/// issue or a Backlog entry and it ends in a pull request, and a reader looking at the
/// row wants to reach either. The issue comes from the run's own <c>githubIssue</c>
/// field, the pull requests from the links its stages recorded, and the Backlog entry
/// from the plan item marker in the prompt the run was started with.
/// </para>
/// <para>
/// <see cref="Url"/> is null for a reference this machine cannot address — a Backlog
/// entry is in this product rather than on a web page, and a surface renders it as
/// text or wires its own way of opening it. Nothing here invents an address.
/// </para>
/// </summary>
/// <param name="Kind">Which sort of work.</param>
/// <param name="Label">What to show: <c>#128</c> for an issue, <c>PR #74</c> for a
/// pull request, the entry's id for a Backlog task.</param>
/// <param name="Title">The item's own title where the file recorded one.</param>
/// <param name="Url">Where it lives, for the references that live somewhere.</param>
/// <param name="Repository">
/// <c>owner/name</c> where the reference names one. This is the one place a run can
/// say which repository it was working in: the run file itself names none.
/// </param>
/// <param name="Plan">
/// The plan a <see cref="DeliveryRunReferenceKind.Task"/> belongs to, and null for
/// every other kind. Carried beside the label rather than folded into it because the
/// two together are what identifies a Backlog entry across plan versions — the app
/// matches on the pair — and a surface that can open one needs both.
/// </param>
/// <param name="EntryId">
/// The stored id of the Backlog entry a <see cref="DeliveryRunReferenceKind.Task"/>
/// names, where something named it by id: the line the app puts on every entry it
/// copies, or the entry that linked the session. The surer of the two ways to find an
/// entry, so a surface that can open one tries it before <see cref="Plan"/> and the
/// label.
/// </param>
public sealed record DeliveryRunReference(
    DeliveryRunReferenceKind Kind,
    string Label,
    string? Title,
    string? Url,
    string? Repository,
    string? Plan = null,
    Guid? EntryId = null) : IValueObject;

/// <summary>
/// One stage of a run.
/// </summary>
/// <param name="Name">The dashboard's stage name, or a positional stand-in when the
/// file named none — an older generation stored stages nameless.</param>
/// <param name="Status">Verbatim, for the reason <see cref="DeliveryRun.Status"/> is.</param>
/// <param name="DurationMs">Wall time from the stage's start to its completion, where
/// both were stamped.</param>
/// <param name="DoneCount">How many times the stage was marked done. More than one is
/// a stage that was re-entered — a build that ran three times before it passed.</param>
public sealed record DeliveryRunStage(string Name, string Status, long? DurationMs, int DoneCount)
{
    /// <summary>
    /// The agents the stage delegated to, in the order they first appeared, or empty
    /// where it delegated nothing — the stage ran in the owner session, whose model
    /// the run file records for the run as a whole and never per stage.
    /// </summary>
    public IReadOnlyList<DeliveryRunStageAgent> Agents { get; init; } = [];

    /// <summary>
    /// How the stage ran, as <c>update_stage</c> last reported it — inline or delegated,
    /// to which agent, on which model — the object verbatim, as JSON text, or null where
    /// the stage holds none. Text for the reason <see cref="DeliveryRun.RunContext"/>
    /// is.
    /// </summary>
    public string? Execution { get; init; }

    /// <summary>
    /// Every sub-agent call the run's insights recorded in this stage, one per call and
    /// in the order they were recorded — where <see cref="Agents"/> counts them per
    /// agent and model, this keeps each call's own time, tokens and tool calls, which is
    /// what a stage's execution panel lists. Empty where the file recorded none.
    /// </summary>
    public IReadOnlyList<DeliveryRunSubAgentRun> SubAgentRuns { get; init; } = [];

    /// <summary>How many tool calls the run's insights filed under this stage.</summary>
    public int ToolCalls { get; init; }

    /// <summary>When the stage's latest pass started, where the writer stamped it —
    /// restamped on every pass, so a stage re-entered after requested changes starts
    /// again.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>When the stage's latest pass ended, or null while it is under way or
    /// where the writer stamped nothing. With <see cref="StartedAt"/> it is the window
    /// the stage's cost is read over (<see cref="DeliveryRunCosts"/>).</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// The scenario page parts the stage ran, as its last <c>update_stage</c> with
    /// <c>evidence</c> reported them — one per part, in the order sent — or empty
    /// where the stage reported none.
    /// </summary>
    public IReadOnlyList<DeliveryScenarioEvidence> Evidence { get; init; } = [];

    /// <summary>
    /// The scenarios the stage reported exercising, as its last <c>update_stage</c>
    /// with <c>scenarios</c> sent them — Verify sends one per scenario page it ran,
    /// its screenshot paths as the evidence, a failed part's own shot among them as
    /// <c>fail.&lt;anchor&gt;.png</c> — or empty where the stage reported none. The
    /// record the surface already writes (<see cref="DeliveryScenario"/>), read back
    /// as written.
    /// </summary>
    public IReadOnlyList<DeliveryScenario> Scenarios { get; init; } = [];

    /// <summary>
    /// Every link the stage recorded, in the order sent — the application Personal
    /// Validation started, a review target, a pull request — or empty where it
    /// recorded none. <see cref="DeliveryRun.References"/> reads the same lists for
    /// the GitHub items alone; this is the whole list, for the stage's own panel.
    /// </summary>
    public IReadOnlyList<DeliveryStageLink> Links { get; init; } = [];

    /// <summary>
    /// The implement ⇄ review round the stage's latest pass worked, counting from 1, as
    /// its <see cref="Execution"/> reported it — Implement and Review send it. Null where
    /// the execution carries none: a run file from before the delivery phases sent it,
    /// or a stage that did not run the work. Never zero in place of absent.
    /// </summary>
    public int? Round { get; init; }

    /// <summary>
    /// The blockers Review left open in that round, as its execution reported them;
    /// <c>0</c> is a clean round. Null where the execution carries none.
    /// </summary>
    public int? Blockers { get; init; }

    /// <summary>
    /// The defects Verify's pass found that review had passed, as its execution reported
    /// them; <c>0</c> is a pass where everything held. Null where the execution carries
    /// none.
    /// </summary>
    public int? DefectsFound { get; init; }
}

/// <summary>
/// One sub-agent call a stage made, as the run's insights recorded it.
/// </summary>
/// <param name="Agent">The agent's name as recorded — a display name where the record
/// carries one.</param>
/// <param name="Model">The model it ran on, verbatim, or null where none was recorded.</param>
/// <param name="DurationMs">How long it ran, where recorded.</param>
/// <param name="Tokens">The tokens it moved in all, where recorded.</param>
/// <param name="ToolCalls">The tool calls it made, where recorded.</param>
/// <param name="Failed">Whether the call did not complete.</param>
public sealed record DeliveryRunSubAgentRun(
    string Agent,
    string? Model,
    long? DurationMs,
    long? Tokens,
    int? ToolCalls,
    bool Failed)
{
    /// <summary>When the call returned, where recorded. With
    /// <see cref="DurationMs"/> it is the window the call's own cost is read over.</summary>
    public DateTimeOffset? EndedAt { get; init; }
}

/// <summary>
/// One agent a stage delegated to, on one model.
/// </summary>
/// <param name="Name">The agent's name as the dashboard recorded it.</param>
/// <param name="Model">The model it ran on, verbatim — the dashboards write both
/// full ids and aliases. Null where only the stage's declaration names the agent,
/// and nothing says what it ran on.</param>
/// <param name="Count">How many times it ran on that model in this stage; zero for
/// an agent the stage declared and no record shows running.</param>
/// <param name="Failed">How many of those runs did not complete.</param>
public sealed record DeliveryRunStageAgent(string Name, string? Model, int Count, int Failed);

/// <summary>Model calls and the tokens they moved, as one bucket of a run's usage.</summary>
public sealed record DeliveryRunTokens(
    long ModelCalls,
    long InputTokens,
    long OutputTokens,
    long ReasoningTokens,
    long CacheReadTokens,
    long CacheWriteTokens);

/// <summary>One stage's share of a run's usage.</summary>
public sealed record DeliveryRunStageTokens(string StageName, DeliveryRunTokens Total, DeliveryRunTokens SubAgent);

/// <summary>
/// What a run cost in tokens.
/// </summary>
/// <param name="Total">The whole run, owner session and sub-agents together.</param>
/// <param name="SubAgent">The part of <paramref name="Total"/> that delegated agents
/// spent. A part, not a second total: the owner's own share is the difference.</param>
/// <param name="ByStage">In stage order, for the stages that recorded any.</param>
/// <param name="Models">Every model the run was observed to call.</param>
public sealed record DeliveryRunTokenUsage(
    DeliveryRunTokens Total,
    DeliveryRunTokens SubAgent,
    IReadOnlyList<DeliveryRunStageTokens> ByStage,
    IReadOnlyList<string> Models);

/// <summary>
/// The owner session's context gauge: how full its window was when last sampled,
/// and the fullest it got.
/// </summary>
public sealed record DeliveryRunContext(long CurrentTokens, long TokenLimit, long PeakTokens)
{
    /// <summary>The peak as a fraction of the limit, or null when the limit is not a
    /// number a fraction can be taken of. A gauge that reported 0 of 0 is not empty,
    /// it is unsampled.</summary>
    public decimal? PeakShare => TokenLimit > 0 ? (decimal)PeakTokens / TokenLimit : null;

    /// <summary>How many times the owner session's context was compacted while the run
    /// was open, as the file's <c>compactions</c> list records them — a run outgrowing
    /// its window. Zero where the file lists none, which every writer before the
    /// telemetry also means; a lower bound past the hundred the telemetry keeps.</summary>
    public int Compactions { get; init; }
}

/// <summary>
/// One slice of a run's tool activity: how many calls, how long they took together,
/// and how many failed.
/// </summary>
public sealed record DeliveryRunInsightGroup(string Name, int Count, long DurationMs, int Failed);

/// <summary>
/// What a source found and what it could not read — the same two lists
/// <see cref="AgentSessionCatalog"/> carries, for the same reason: one dashboard's
/// folder being unreadable is not a reason to blank the other's runs, and the surface
/// should be able to say which half is missing.
/// </summary>
/// <param name="Runs">Every run every readable folder holds. No cap, unlike sessions:
/// a run is a piece of work somebody started on purpose, there are a few hundred
/// rather than a few thousand, and most of them join rows the list already has rather
/// than adding rows.</param>
/// <param name="Unreadable">The dashboards whose folder could not be read, by name.</param>
public sealed record DeliveryRunCatalog(IReadOnlyList<DeliveryRun> Runs, IReadOnlyList<string> Unreadable) : IValueObject
{
    public static DeliveryRunCatalog Empty { get; } = new([], []);
}

/// <summary>
/// Where the delivery runs on a machine come from. A second port beside
/// <see cref="IAgentSessionSource"/> rather than a widening of it: a host that wants
/// the session list is not thereby asking for every run file in the profile to be
/// parsed, and the two are read from different folders by different code.
/// </summary>
public interface IDeliveryRunSource
{
    Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The dashboards' key for a worktree, derived from its path the way the dashboards
/// derive it: the folder's leaf with anything outside <c>[A-Za-z0-9._-]</c> replaced
/// by a hyphen, then a hyphen and the first eight hex characters of the SHA-1 of the
/// lower-cased full path. Both dashboard servers compute exactly this from the git
/// top level of wherever they were started, and it is the only bridge between a run
/// file and the folder it was about — the hash is one-way, so the bridge can be
/// crossed from the session's side only.
/// </summary>
public static partial class DeliveryRunWorktrees
{
    /// <summary>The key for one folder, or null for a blank path — a session whose
    /// folder did not travel has nothing to be keyed on.</summary>
    public static string? KeyOf(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;

        var root = folder.TrimEnd('\\', '/');

        if (root.Length == 0) return null;

        var leaf = root[(Math.Max(root.LastIndexOf('\\'), root.LastIndexOf('/')) + 1)..];
        var slug = Unsafe().Replace(leaf, "-");

        if (slug.Length == 0) slug = "project";

        // A short, stable name for a folder, not a security boundary: another
        // algorithm would re-key every run already recorded under this one.
#pragma warning disable CA5350
        var hash = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(root.ToLowerInvariant())))[..8];
#pragma warning restore CA5350

        return $"{slug}-{hash}";
    }

    /// <summary>
    /// The keys of a folder and of every folder above it, nearest first. A session's
    /// folder is where the agent was started, and that is not always the worktree's
    /// top level — a session opened in <c>src/</c> ran in the worktree above it, and
    /// the dashboard keyed its runs on that. The caller takes the first key it knows.
    /// </summary>
    public static IEnumerable<string> KeysUpFrom(string? folder)
    {
        var current = folder;

        while (KeyOf(current) is { } key)
        {
            yield return key;

            var root = current!.TrimEnd('\\', '/');
            var cut = Math.Max(root.LastIndexOf('\\'), root.LastIndexOf('/'));

            if (cut <= 0) yield break;

            current = root[..cut];
        }
    }

    [GeneratedRegex("[^a-zA-Z0-9._-]")]
    private static partial Regex Unsafe();
}

/// <summary>
/// One row of the session list: a session, the delivery runs it drove, or a run the
/// list holds no session for — <b>one list, whichever side arrived first.</b>
/// <para>
/// The row is the unit the list shows, and the session is not, because the two
/// sources describe the same piece of work from different sides and neither is
/// complete without the other. A session record says who was working where and for
/// how long; a run file says what the work was and what it cost. A row that had to be
/// a session would drop every run whose session aged out of the reading, and a list
/// that kept those as a second table would make the reader learn which table to look
/// in — which is the question the row answers for them.
/// </para>
/// <para>
/// Every fact a surface reads off a row comes from whichever source has it, and the
/// row says nothing either source did not. A run-only row's title is the worktree's
/// name, because that is what the dashboard recorded; its state is Finished, because
/// there is no liveness evidence for it — a session still running would be in the
/// reading and the run would have joined it. A session row's repository is the
/// session's, and where the agent recorded none, the tracker item a run of it named:
/// a recorded fact from a second source, which is not the guess from a path leaf the
/// Session Log forbids.
/// </para>
/// </summary>
/// <param name="Session">The session, or null for a row the runs alone account for.</param>
/// <param name="Runs">The runs, most recently updated first. Exactly one on a row with
/// no session, unless a schedule fired them — then every session-less run of that
/// schedule in that repository; any number on a session's row.</param>
public sealed record SessionRow(AgentSession? Session, IReadOnlyList<DeliveryRun> Runs) : IValueObject
{
    /// <summary>
    /// A session row's title is the session's sidebar title where its desktop record names
    /// one, and the session's own display title otherwise
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// effect is the sidebar title taking the display title's place in <see cref="Title"/>.
    /// </summary>
    public static readonly Effect ASessionRowIsCalledWhatTheDesktopAppCallsIt =
        Rule.Effect("sessions.session-log.a-session-row-is-called-what-the-desktop-app-calls-it");

    /// <summary>A row with no session is titled by the schedule that fired its runs or else
    /// its run's worktree, dated by the run, and placed on the environment that read the run
    /// file. The effect is the run's title in <see cref="Title"/>; the run's dates and
    /// environment are read where the session's would be.</summary>
    public static readonly Effect ARunOnlyRowSpeaksWithItsRunsFacts =
        Rule.Effect("sessions.session-log.a-run-only-row-speaks-with-its-runs-facts");

    /// <summary>A row with no session reads Finished, so the live view never keeps one. The
    /// effect is that state, in <see cref="State"/>.</summary>
    public static readonly Effect ARunOnlyRowIsFinished =
        Rule.Effect("sessions.session-log.a-run-only-row-is-finished");

    /// <summary>A row for a session with no runs on it.</summary>
    public static SessionRow Of(AgentSession session) => new(session, []);

    private DeliveryRun First => Runs[0];

    /// <summary>
    /// The schedule this row stands for, where it is a row of scheduled runs rather
    /// than of a session or a single run — see <see cref="SessionRows"/>. Null
    /// otherwise.
    /// </summary>
    public string? Schedule => Session is null && First.Scheduled && !string.IsNullOrWhiteSpace(First.Schedule)
        ? First.Schedule
        : null;

    /// <summary>The identifier a surface keys the row on: the session's, the schedule's
    /// and repository's for a row of scheduled runs — which keeps its key while new runs
    /// arrive on it — or the run's, each under a prefix that keeps them from ever
    /// colliding.</summary>
    public string Key => Session is { } session
        ? $"{session.Kind}/{session.Id}"
        : Schedule is { } schedule
            ? $"schedule/{schedule}/{First.Repository}"
            : $"run/{First.Dashboard}/{First.Worktree}/{First.Id}";

    /// <summary>The session's id, or the run's. What tests and groupings read.</summary>
    public string Id => Session?.Id ?? First.Id;

    /// <summary>Which agent. A run with no session is Claude's: both dashboards are
    /// Claude Code plugins, and the hooks that fed the file were Claude's.</summary>
    public AgentSessionKind Kind => Session?.Kind ?? AgentSessionKind.Claude;

    public string EnvironmentId => Session?.EnvironmentId ?? First.EnvironmentId;

    public string Environment => Session?.Environment ?? First.Environment;

    /// <summary>The name the Claude desktop app's sidebar gives the session, where it
    /// gives one (<see cref="AgentSession.DesktopTitle"/>), else the session's title;
    /// for a row of scheduled runs the schedule's name, since each run cut a worktree of
    /// its own and none of those names is the row's; otherwise the run's worktree.</summary>
    public string Title => Session is { } session ? SessionTitle(session) : RunTitle();

    private static string SessionTitle(AgentSession session)
    {
        var title = new StrongBox<string>(session.Title);
        ASessionRowIsCalledWhatTheDesktopAppCallsIt.Apply(title, session.DesktopTitle, static (called, sidebar) =>
        {
            if (sidebar is not null) called.Value = sidebar;
        });

        return title.Value!;
    }

    private string RunTitle()
    {
        var title = new StrongBox<string>(string.Empty);
        ARunOnlyRowSpeaksWithItsRunsFacts.Apply(title, this, static (called, row) => called.Value = row.Schedule ?? row.First.WorktreeName);

        return title.Value!;
    }

    /// <summary>The session's folder, where there is a session. A run knows only its
    /// worktree key, which is not a path anyone can open.</summary>
    public string WorkingFolder => Session?.WorkingFolder ?? string.Empty;

    /// <summary>
    /// Every repository this row could be said to be about, in confidence order:
    /// what the agent recorded, what this product placed the session's folder under,
    /// and the repository a run of it named a tracker item in. Ordered, because the
    /// first is the one to show; enumerated, because a narrowing matches on any of
    /// them — a row is about one repository however the product came to know which.
    /// </summary>
    public IEnumerable<string?> Repositories
    {
        get
        {
            if (Session is { } session)
            {
                yield return session.Repository;
                yield return session.ResolvedRepository;
            }

            foreach (var run in Runs)
            {
                yield return run.Repository;
            }

            foreach (var reference in Runs.SelectMany(run => run.References))
            {
                yield return reference.Repository;
            }
        }
    }

    public string? Repository =>
        Repositories.FirstOrDefault(repository => !string.IsNullOrWhiteSpace(repository));

    /// <summary>Whether the repository shown was placed by this product rather than
    /// recorded by the agent — the case the cell's hint and title exist for. A
    /// repository a run's tracker item named is recorded too, by the dashboard, so
    /// only the session's own resolution counts here.</summary>
    public bool RepositoryResolved =>
        Session is { } session
        && string.IsNullOrWhiteSpace(session.Repository)
        && !string.IsNullOrWhiteSpace(session.ResolvedRepository);

    public string? Branch => Session?.Branch;

    /// <summary>
    /// The pull requests the session linked itself to that no run on this row already
    /// names — one pull request is one reference on screen, and a run's line under the
    /// row is where a run's own pull request is drawn. Matched on the URL, or on the
    /// repository and the <c>PR #n</c> label a run writes where it carried no URL. Empty
    /// both where the session linked none and where it could not say: neither has
    /// anything to draw.
    /// </summary>
    public IReadOnlyList<AgentPullRequest> PullRequests
    {
        get
        {
            if (Session?.PullRequests is not { Count: > 0 } linked) return [];

            var named = Runs
                .SelectMany(run => run.References)
                .Where(reference => reference.Kind is DeliveryRunReferenceKind.PullRequest)
                .ToList();

            bool NamedByRun(AgentPullRequest pr) => named.Any(reference =>
                (!string.IsNullOrWhiteSpace(reference.Url) && string.Equals(reference.Url.Trim(), pr.Url.Trim(), StringComparison.OrdinalIgnoreCase))
                || (string.Equals(reference.Repository, pr.Repository, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(reference.Label, $"PR #{pr.Number}", StringComparison.Ordinal)));

            return
            [
                .. linked
                    .Where(pr => !NamedByRun(pr))
                    .DistinctBy(pr => pr.Url.Trim(), StringComparer.OrdinalIgnoreCase)
            ];
        }
    }

    /// <summary>
    /// What a run's line on this row draws: the run's own references, and on the most
    /// recently updated run, the <see cref="PullRequests"/> no run named. Those are still
    /// the work the row's run delivered — the run just never wrote the link down, which
    /// is what happens when a host's own Create PR button takes over from a flow — and
    /// the run's line, under the State column, is where a reader looks for a delivered
    /// pull request. One run and not every run, so a pull request stays one reference
    /// on screen.
    /// </summary>
    public IReadOnlyList<DeliveryRunReference> ReferencesFor(DeliveryRun run)
    {
        if (Runs.Count == 0 || !ReferenceEquals(run, First)) return run.References;

        var unnamed = PullRequests;

        return unnamed.Count == 0
            ? run.References
            :
            [
                .. run.References,
                .. unnamed.Select(pr => new DeliveryRunReference(
                    DeliveryRunReferenceKind.PullRequest,
                    $"PR #{pr.Number}",
                    Title: null,
                    pr.Url,
                    string.IsNullOrWhiteSpace(pr.Repository) ? null : pr.Repository))
            ];
    }

    public DateTimeOffset? StartedAt => Session is { } session ? session.StartedAt : First.StartedAt;

    public DateTimeOffset LastActivityAt => Session?.LastActivityAt ?? First.UpdatedAt;

    /// <summary>The session's state; Finished for a row with no session, for the reason
    /// the type's summary gives.</summary>
    public AgentSessionState State => Session?.State ?? RunState();

    private static AgentSessionState RunState()
    {
        var state = new StrongBox<AgentSessionState>();
        ARunOnlyRowIsFinished.Apply(state, AgentSessionState.Finished, static (reads, finished) => reads.Value = finished);

        return state.Value;
    }

    /// <summary>Local for a run-only row: a run file is read off this machine's own
    /// disk, and nothing replicates one.</summary>
    public AgentSessionOrigin Origin => Session?.Origin ?? AgentSessionOrigin.Local;

    /// <summary>Whether the row is a run the list holds no session for.</summary>
    public bool RunOnly => Session is null;

    /// <summary>
    /// How long the row's work went on: from its start to its last activity, or null
    /// where nothing dated the start.
    /// </summary>
    public TimeSpan? Duration => StartedAt is { } started && LastActivityAt >= started
        ? LastActivityAt - started
        : null;

    /// <summary>
    /// The model the row's work mostly ran on, verbatim, or null where nothing
    /// recorded one.
    /// <para>
    /// The session's own usage first — the model it spent the most output on, since a
    /// session that called a small model for a few lookups still ran on the large one
    /// — and otherwise the first model the row's runs observed. Never a default: a
    /// row with no recorded model says so rather than borrowing the usual one.
    /// </para>
    /// </summary>
    public string? Model =>
        Session?.ModelUsage is { Count: > 0 } usage
            ? usage.OrderByDescending(model => model.OutputTokens).First().Model
            : Runs.SelectMany(run => run.TokenUsage?.Models ?? []).FirstOrDefault(model => !string.IsNullOrWhiteSpace(model));

    /// <summary>
    /// The output tokens the row's work spent: the session's own, summed over its
    /// models, or — for a row with none — its runs' totals. Null where neither side
    /// recorded any, which is never the same as zero.
    /// </summary>
    public long? OutputTokens =>
        Session?.ModelUsage is { Count: > 0 } usage
            ? usage.Sum(model => model.OutputTokens)
            : Runs.Any(run => run.TokenUsage is not null)
                ? Runs.Sum(run => run.TokenUsage?.Total.OutputTokens ?? 0)
                : null;

    /// <summary>
    /// The reasoning effort the owner session ran at, as a run on this row recorded
    /// it, or null where none did — see <see cref="DeliveryRunExecutions.OwnerEffort"/>.
    /// The most recently updated run that recorded one wins.
    /// </summary>
    public string? Effort => Runs.Select(DeliveryRunExecutions.OwnerEffort).FirstOrDefault(effort => effort is not null);

    /// <summary>
    /// The session the row stands for: its own, else the first one its runs name — the
    /// session whose requests answer for the row's effort and cost.
    /// </summary>
    public string? OwnerSessionId =>
        Session?.Id is { Length: > 0 } id ? id : Runs.SelectMany(run => run.SessionIds).FirstOrDefault(session => !string.IsNullOrWhiteSpace(session));

    /// <summary>
    /// The reasoning effort the owner session ran at, preferring what its own main-loop
    /// requests reported — see <see cref="DeliveryRunExecutions.TelemetryEffort"/> — over
    /// the run files' <see cref="Effort"/>; null where neither recorded one.
    /// </summary>
    public string? EffortFrom(IEnumerable<ClaudeApiRequest> requests) =>
        DeliveryRunExecutions.TelemetryEffort(OwnerSessionId, requests, Model) ?? Effort;
}

/// <summary>
/// Building the list: which run belongs on which session's row, and which runs are
/// rows of their own. A pure function over what it is given, like
/// <see cref="AgentSessionGroups"/>, so the rule can be tested without a profile
/// underneath it.
/// <para>
/// <b>The worktree is the key.</b> A run file is filed under the dashboard's key for
/// the worktree it ran in, and a session records the folder it ran in; the same key
/// derived from that folder — or from a folder above it, since a session may be started
/// below the worktree's top level — is what says the two were in the same place. No
/// session id is involved, because no run file carries one.
/// </para>
/// <para>
/// <b>The window is the tiebreak, and also a condition.</b> A worktree is worked in by
/// several sessions over its life — the plan that asks for a change, the session that
/// makes it, the one that resumes it after a handoff — so a place alone would put a
/// week-old run on today's session in the same checkout. A run joins a session that
/// was active while the run was open; of several, the one whose start is nearest the
/// run's own, which is the session that opened it. A run whose file does not date its
/// start is placed by its last update, the one moment it is known to have existed.
/// </para>
/// <para>
/// A run that matches nothing is a row of its own, never dropped: its session may be
/// older than the reading keeps, or read on another environment without its files.
/// The row says so, and shows what the run recorded.
/// </para>
/// </summary>
public static class SessionRows
{
    // The Run Attachment rules (.devbook/domain/sessions/domain.invariants.md
    // #run-attachment, local ADR 0079), each applied in Of().

    /// <summary>A run that names the sessions that drove it joins the first of them the
    /// list holds, and is never attached by its worktree. The effect is that join.</summary>
    public static readonly Effect ARunThatNamesItsSessionsJoinsByIdentity =
        Rule.Effect("sessions.run-attachment.a-run-that-names-its-sessions-joins-by-identity");

    /// <summary>A run naming no session joins a session in its worktree only when the
    /// session's activity window overlaps the run's: asked of each candidate.</summary>
    public static readonly Guard<(AgentSession Session, DeliveryRun Run)> ARunThatNamesNoSessionJoinsByPlaceAndTime =
        Rule.Guard<(AgentSession Session, DeliveryRun Run)>(
            "sessions.run-attachment.a-run-that-names-no-session-joins-by-place-and-time",
            pair => Overlaps(pair.Session, pair.Run),
            pair => $"Session '{pair.Session.Id}' was not active while run '{pair.Run.Id}' was open.");

    /// <summary>A run that joins no session becomes a row of its own, or joins its
    /// schedule's row, and is never left out. The effect is that keeping.</summary>
    public static readonly Effect ARunThatMatchesNothingIsNeverDropped =
        Rule.Effect("sessions.run-attachment.a-run-that-matches-nothing-is-never-dropped");

    public static IReadOnlyList<SessionRow> Of(IReadOnlyList<AgentSession> sessions, IReadOnlyList<DeliveryRun> runs)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(runs);

        if (runs.Count == 0) return [.. sessions.Select(SessionRow.Of)];

        // A run that names the sessions that drove it joins the first of them the list
        // holds, and no guess is made for it.
        var byId = sessions
            .GroupBy(session => session.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // Case-insensitively, because the two sides spell the leaf differently on
        // purpose: the dashboard slugs git's own casing of the top level, and a
        // session records the folder as the agent was launched in it — which on
        // Windows may be the same folder in a different case. The hash half is
        // already case-blind, since both sides lower-case the path before hashing.
        var worktrees = runs.Select(run => run.Worktree).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Each session's worktree key: the first key up its folder that any run was
        // filed under. Computed once per session, not once per run per session — a
        // hash per ancestor per pair is the version of this that is too slow to ship.
        var bySession = sessions
            .Select(session => (Session: session, Worktree: KeysOf(session).FirstOrDefault(worktrees.Contains)))
            .Where(pair => pair.Worktree is not null)
            .GroupBy(pair => pair.Worktree!, pair => pair.Session, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        var attached = new Dictionary<AgentSession, List<DeliveryRun>>(ReferenceEqualityComparer.Instance);
        var alone = new List<SessionRow>();
        var scheduled = new List<DeliveryRun>();

        foreach (var run in runs.OrderByDescending(run => run.UpdatedAt))
        {
            var named = new StrongBox<AgentSession?>();
            ARunThatNamesItsSessionsJoinsByIdentity.Apply(named, (run, byId), static (joined, of) =>
                joined.Value = of.run.SessionIds.Select(id => of.byId.GetValueOrDefault(id)).FirstOrDefault(session => session is not null));

            var owner = named.Value
                ?? (run.SessionIds.Count == 0 && bySession.TryGetValue(run.Worktree, out var candidates)
                    ? candidates.Where(session => ARunThatNamesNoSessionJoinsByPlaceAndTime.Check((session, run))).OrderBy(session => Distance(session, run)).FirstOrDefault()
                    : null);

            if (owner is null)
            {
                ARunThatMatchesNothingIsNeverDropped.Apply((alone, scheduled), run, static (kept, stray) =>
                {
                    if (stray.Scheduled && !string.IsNullOrWhiteSpace(stray.Schedule))
                    {
                        kept.scheduled.Add(stray);
                    }
                    else
                    {
                        kept.alone.Add(new SessionRow(null, [stray]));
                    }
                });

                continue;
            }

            if (!attached.TryGetValue(owner, out var list))
            {
                attached[owner] = list = [];
            }

            list.Add(run);
        }

        // A schedule's runs are one row per schedule and repository. Every scheduled run
        // cuts a worktree of its own, so filed by worktree each would be a row of its
        // own — a weekly sweep a new line every week, each titled by a folder nobody
        // will open again. The runs keep their order, newest first, so the row reads
        // as the schedule's history.
        var schedules = scheduled
            .GroupBy(run => (Schedule: run.Schedule!.Trim(), Repository: run.Repository?.Trim() ?? string.Empty), ScheduleComparer.Instance)
            .Select(group => new SessionRow(null, [.. group]));

        return
        [
            .. sessions.Select(session => new SessionRow(session, attached.TryGetValue(session, out var list) ? list : [])),
            .. schedules,
            .. alone
        ];
    }

    /// <summary>A schedule and a repository, compared without regard to case — the
    /// catalog name and <c>owner/name</c> are both case-blind where they come from.</summary>
    private sealed class ScheduleComparer : IEqualityComparer<(string Schedule, string Repository)>
    {
        public static readonly ScheduleComparer Instance = new();

        public bool Equals((string Schedule, string Repository) x, (string Schedule, string Repository) y) =>
            string.Equals(x.Schedule, y.Schedule, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Repository, y.Repository, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Schedule, string Repository) key) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(key.Schedule),
                StringComparer.OrdinalIgnoreCase.GetHashCode(key.Repository));
    }

    /// <summary>The keys a session can be matched on: every folder up from its own
    /// where it has one, and otherwise the one key its record carried.</summary>
    private static IEnumerable<string> KeysOf(AgentSession session) =>
        !string.IsNullOrWhiteSpace(session.WorkingFolder) ? DeliveryRunWorktrees.KeysUpFrom(session.WorkingFolder)
            : session.WorktreeKey is { } key ? [key]
            : [];

    /// <summary>Whether the session was active at any point while the run was open.
    /// A session with no recorded start is taken to have started when it was last
    /// active, which is the narrowest honest window rather than an open-ended one.</summary>
    private static bool Overlaps(AgentSession session, DeliveryRun run)
    {
        var sessionStart = session.StartedAt ?? session.LastActivityAt;
        var runStart = run.StartedAt ?? run.UpdatedAt;

        return sessionStart <= run.UpdatedAt && session.LastActivityAt >= runStart;
    }

    private static TimeSpan Distance(AgentSession session, DeliveryRun run) =>
        ((session.StartedAt ?? session.LastActivityAt) - (run.StartedAt ?? run.UpdatedAt)).Duration();
}
