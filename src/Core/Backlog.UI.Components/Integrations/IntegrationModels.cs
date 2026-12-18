namespace Backlog.UI.Components.Integrations;

/// <summary>
/// The outside tool an affordance is about.
/// <para>
/// <see cref="None"/> is a real member and not an oversight: plenty of acts —
/// "Ask AI" on a surface that has not chosen a model yet, a copy — belong to no
/// provider at all, and a mark drawn for them would be a mark that says nothing.
/// <c>ProviderMark</c> renders literally nothing for it, so a bar of
/// provider-less actions has no phantom gap where a glyph would have been.
/// </para>
/// </summary>
public enum IntegrationProvider
{
    None,
    GitHub,
    Copilot,
    Claude,
    VsCode
}

/// <summary>What kind of thing a reference points at. It picks the glyph alone:
/// an open issue and an open pull request are the same state and the same word,
/// and at Compact density the glyph is the only thing that separates them.</summary>
public enum IntegrationLinkKind
{
    Issue,
    PullRequest,
    Session,
    Other
}

/// <summary>
/// The state of an issue or a pull request. <see cref="Merged"/> stays apart from
/// <see cref="Closed"/> because for a pull request they mean opposite things;
/// <see cref="Unknown"/> is "not looked", never "closed".
/// </summary>
public enum IntegrationArtifactState
{
    Unknown,
    Open,
    Draft,
    Merged,
    Closed
}

/// <summary>
/// How a pull request's checks stand — the roll-up of every check on its head
/// commit, as the host read it. <see cref="None"/>, the default, draws nothing: it means
/// either no checks or not read, and staleness is the host's freshness line's to say.
/// </summary>
public enum IntegrationCheckState
{
    None,
    Pending,
    Passing,
    Failing
}

/// <summary>
/// What a pull request's reviewers decided, as the host read GitHub's review
/// decision.
/// <para>
/// <see cref="None"/> is the default, for the same reason
/// <see cref="IntegrationCheckState.None"/> is: it covers both "this repository asks
/// for no review" and "nobody has read it", and a link has nothing true to say about
/// either.
/// </para>
/// </summary>
public enum IntegrationReviewState
{
    None,
    ReviewRequired,
    Approved,
    ChangesRequested
}

/// <summary>
/// The state of an agent session — a Copilot CLI run, a Claude session.
/// </summary>
public enum IntegrationSessionState
{
    Unknown,
    Starting,
    Running,

    /// <summary>The session asked a question and nobody has answered it. Correct
    /// behaviour, and the reason <see cref="Stalled"/> exists as a separate
    /// member rather than the two collapsing into one "idle".</summary>
    Waiting,

    /// <summary>Running, but nothing has moved for longer than it should have.
    /// <para>
    /// <b>Computed by the host, never here.</b> A threshold is a policy and a
    /// policy needs a clock; this library has neither, and a timer added to a
    /// component would put the product's monitoring rule in the one place nobody
    /// would think to look for it. The host decides and passes this member in —
    /// so nothing in this family ever advances a session into it on its own.
    /// </para></summary>
    Stalled,

    Finished,
    Failed
}

/// <summary>
/// Whether the agent's own app still holds a session open — in its sidebar — or has
/// archived it. Orthogonal to <see cref="IntegrationSessionState"/>: a session's
/// liveness says whether it is working, this says whether anyone kept it around.
/// <para>
/// Drawn only on a <see cref="IntegrationSessionState.Finished"/> session
/// (<see cref="IntegrationStates.ShownPresence"/>). A live one is worth saying as
/// live, whatever its app does with it; liveness wins.
/// </para>
/// </summary>
public enum IntegrationSessionPresence
{
    /// <summary>No record to say — a CLI-only session, another provider, another
    /// machine. Not open: nothing is drawn for it.</summary>
    Unknown,

    /// <summary>The app still holds it open.</summary>
    Open,

    /// <summary>The app has archived it.</summary>
    Archived
}

/// <summary>
/// Why the product cannot perform an act.
/// <para>
/// <see cref="FeatureOff"/> rather than <c>Disabled</c>: <c>Disabled</c> already
/// means something on every button in this library, and the two words next to
/// each other would be read as the same thing when they are not — one is a
/// setting the reader can go and change, the other is a control that is inert.
/// </para>
/// </summary>
public enum IntegrationAvailability
{
    Available,
    NotAuthorized,
    NotInstalled,
    Offline,
    FeatureOff
}

/// <summary>Where one act has got to. The host owns this and hands it in; no
/// component in this family advances it.</summary>
public enum IntegrationActionState
{
    Idle,
    Confirming,
    Running,
    Succeeded,
    Failed
}

/// <summary>
/// How a reference disagrees with what the product believes locally.
/// <para>
/// Drift is always <em>about</em> a specific link, so it has no life away from
/// one: it is an enum and a parameter on <c>IntegrationLink</c> rather than a
/// component of its own, and it draws a second chip beside the artifact's own —
/// which is exactly what "a state distinct from the artifact's" looks like on a
/// screen.
/// </para>
/// </summary>
public enum IntegrationDrift
{
    None,
    LocalAhead,
    RemoteAhead,
    Detached
}

/// <summary>
/// How much room the surface is giving. It selects a button shape, a size and a
/// visible budget together, because those three always move together and a host
/// that could set them separately would eventually set two of them wrong.
/// </summary>
public enum IntegrationDensity
{
    /// <summary>Icon and label, default size, four visible. A section header, an
    /// entry detail pane.</summary>
    Toolbar,

    /// <summary>Icon and label, small, three visible. A row inside content, a
    /// devbook chapter footer.</summary>
    Inline,

    /// <summary>Icon only, small, two visible. A backlog list row, a roadmap
    /// bar. The label is still there — on the accessible name and the title —
    /// because an icon on its own says nothing.</summary>
    Compact,

    /// <summary>No visible budget at all: the set is one trigger inside a host's
    /// own menu. Pinned acts still show, which is what keeps copy and Ask AI
    /// reachable from a menu-density surface.</summary>
    Menu
}

/// <summary>How an act competes for the visible budget.</summary>
public enum IntegrationProminence
{
    /// <summary>Pinned visible at every density. This is the whole mechanism
    /// behind "Ask AI is invokable from any section": it is a property of the
    /// collapse rule rather than of any component, so no surface has to remember
    /// to mount it.</summary>
    Primary,

    /// <summary>Fills the budget in the order it was given.</summary>
    Standard,

    /// <summary>Removed from the visible list unconditionally.</summary>
    Overflow
}

/// <summary>What an AI wrote, and therefore what accepting it would do.</summary>
public enum AiProposalKind
{
    Rewrite,
    CommentResolution,
    Answer
}

/// <summary>
/// Whether a proposal is still a question.
/// <para>
/// <see cref="Accepted"/> and <see cref="Rejected"/> are kept rather than the
/// card disappearing, because the difference between provenance and a
/// confirmation dialog is what survives the click.
/// </para>
/// </summary>
public enum AiProposalState
{
    Proposed,
    Accepted,
    Rejected
}

/// <summary>
/// Whether the product can perform an act at all, and if not, why — the one
/// primitive behind all four causes. Built only with a cause, so no host draws a bare
/// disabled integration button (.devbook/design/interaction-guidelines.md#action-density-and-overflow).
/// A plain value with no callback, so readinesses compare without invoking anything.
/// </summary>
/// <param name="Availability">The cause.</param>
/// <param name="Subject">What is unavailable — "GitHub", "VS Code", "Copilot
/// CLI" — read into the default sentence.</param>
/// <param name="Reason">The sentence, where the default one is not right for the
/// surface; null takes the default.</param>
/// <param name="RemedyLabel">What the way out is called. Drawn only where a component
/// was also given a delegate to raise.</param>
public sealed record IntegrationReadiness(
    IntegrationAvailability Availability,
    string? Subject = null,
    string? Reason = null,
    string? RemedyLabel = null)
{
    /// <summary>Nothing is in the way. The default for every act that does not
    /// say otherwise.</summary>
    public static readonly IntegrationReadiness Ready = new(IntegrationAvailability.Available);

    public static IntegrationReadiness NotAuthorized(string subject, string? remedy = null) =>
        new(IntegrationAvailability.NotAuthorized, subject, RemedyLabel: remedy);

    public static IntegrationReadiness NotInstalled(string subject, string? remedy = null) =>
        new(IntegrationAvailability.NotInstalled, subject, RemedyLabel: remedy);

    /// <summary>No subject, because offline is not about one tool — and no
    /// remedy either, because there is nothing a reader can press that would put
    /// the network back.</summary>
    public static IntegrationReadiness Offline() => new(IntegrationAvailability.Offline);

    public static IntegrationReadiness FeatureOff(string subject, string? remedy = null) =>
        new(IntegrationAvailability.FeatureOff, subject, RemedyLabel: remedy);

    public bool IsAvailable => Availability is IntegrationAvailability.Available;
}

/// <summary>
/// One outward act, as a value: a surface adds an integration by adding a record to a list,
/// so the same acts look the same on every surface.
/// </summary>
/// <param name="Id">Stable across renders, and the identifier a host logs against
/// (.devbook/domain/work/domain.task.md#usage-event).</param>
/// <param name="Label">What it is called, in the imperative: "Create GitHub
/// issue", not "GitHub issue".</param>
/// <param name="Provider">Selects the mark. <see cref="IntegrationProvider.None"/>
/// draws nothing at all.</param>
/// <param name="Description">A longer sentence, for a title or a menu row.</param>
/// <param name="Prominence">How it competes for the visible budget.</param>
/// <param name="Readiness">Null means <see cref="IntegrationReadiness.Ready"/>; nullable
/// because a record parameter default has to be a compile-time constant.</param>
/// <param name="State">Where the act has got to. Owned by the host.</param>
/// <param name="ConfirmLabel">Non-null makes the first press a confirmation
/// rather than the act itself.</param>
/// <param name="StatusMessage">The line a succeeded or failed act leaves behind.
/// Null takes a default built from <paramref name="Label"/>.</param>
/// <param name="CopyText">Non-null means this act is a clipboard copy, which a bar
/// renders with <c>CopyButton</c>, the component that owns the clipboard interop.</param>
/// <param name="Destructive">Colours the confirmation as a danger rather than a
/// primary; an idle destructive act still looks like an act.</param>
public sealed record IntegrationActionSpec(
    string Id,
    string Label,
    IntegrationProvider Provider = IntegrationProvider.None,
    string? Description = null,
    IntegrationProminence Prominence = IntegrationProminence.Standard,
    IntegrationReadiness? Readiness = null,
    IntegrationActionState State = IntegrationActionState.Idle,
    string? ConfirmLabel = null,
    string? StatusMessage = null,
    string? CopyText = null,
    bool Destructive = false)
{
    /// <summary>The readiness with null read as ready. Every component in this
    /// family reads it through here, so "null means ready" is decided once.</summary>
    public IntegrationReadiness ReadinessOrReady => Readiness ?? IntegrationReadiness.Ready;

    /// <summary>Whether this act is a clipboard copy, and so <c>CopyButton</c>'s
    /// rather than <c>IntegrationAction</c>'s.</summary>
    public bool IsCopy => CopyText is not null;
}

/// <summary>Where a linked artifact lives. Carries the projection's
/// <c>repo_id</c>, so a host groups by the same identity it stores.</summary>
public sealed record IntegrationRepositoryRef(
    string Id,
    string FullName,
    string? Alias = null)
{
    /// <summary>What a group heading says: the alias where a host has one,
    /// because "owner/name" is mostly punctuation to a reader who already knows
    /// which repository they are looking at.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? FullName : Alias;

    /// <summary>
    /// Which of the sanctioned identity hues this repository wears, 1 to 5, or null
    /// when the host has not said.
    /// <para>
    /// The number arrives from the caller for the same reason a roadmap group's colour
    /// does: the library declines to pick these. Which repository is which is a
    /// workspace question, and a component that worked it out would be a second answer
    /// to it. Null draws no mark, which is the honest rendering of "nobody said".
    /// </para>
    /// </summary>
    public int? Colour { get; init; }
}

/// <summary>
/// A reference to something that lives outside the product. One flat record whose
/// factories make a wrong pairing of the two state fields unreachable.
/// </summary>
/// <param name="Id">The projection's <c>external_id</c>.</param>
/// <param name="Provider">Selects the mark.</param>
/// <param name="Kind">Selects the glyph for the states that have two of them.</param>
/// <param name="Label">Short and scannable: "#128", "PR #74", "session 4a1c".</param>
/// <param name="Title">The issue, pull request or session title. Dropped at
/// Compact density.</param>
/// <param name="Url">Where it is; null renders a button instead, as for a local Copilot
/// CLI session.</param>
/// <param name="ArtifactState">Set for an issue or a pull request.</param>
/// <param name="SessionState">Set for a session.</param>
/// <param name="Drift">How the artifact disagrees with local truth.</param>
/// <param name="DriftNote">The host's own sentence about the disagreement, where
/// the default is too general to act on.</param>
/// <param name="Repository">Where it lives. Drives grouping, and becomes a heading
/// only when there is more than one.</param>
/// <param name="Checks">A pull request's check roll-up, drawn as a small mark after
/// the label. <see cref="IntegrationCheckState.None"/> draws nothing.</param>
/// <param name="AutoMerge">Whether GitHub holds the pull request to merge by itself once
/// its requirements are met, drawn as a mark after the checks.</param>
/// <param name="Review">A pull request's review state, as GitHub decided it.
/// <see cref="IntegrationReviewState.None"/> says nothing.</param>
public sealed record IntegrationLinkRef(
    string Id,
    IntegrationProvider Provider,
    IntegrationLinkKind Kind,
    string Label,
    string? Title = null,
    string? Url = null,
    IntegrationArtifactState? ArtifactState = null,
    IntegrationSessionState? SessionState = null,
    IntegrationDrift Drift = IntegrationDrift.None,
    string? DriftNote = null,
    IntegrationRepositoryRef? Repository = null,
    IntegrationCheckState Checks = IntegrationCheckState.None,
    bool AutoMerge = false,
    IntegrationReviewState Review = IntegrationReviewState.None)
{
    /// <summary>Whether a session's own app still holds it open or has archived it.
    /// Drawn on a finished session only (<see cref="IntegrationSessionPresence"/>);
    /// <see cref="IntegrationSessionPresence.Unknown"/> draws nothing. An init member
    /// rather than a parameter, so no positional construction changes meaning.</summary>
    public IntegrationSessionPresence SessionPresence { get; init; }

    public static IntegrationLinkRef Issue(
        string id,
        string label,
        IntegrationArtifactState state,
        string? title = null,
        string? url = null,
        IntegrationDrift drift = IntegrationDrift.None,
        string? driftNote = null,
        IntegrationRepositoryRef? repository = null) =>
        new(id, IntegrationProvider.GitHub, IntegrationLinkKind.Issue, label, title, url,
            ArtifactState: state, SessionState: null, Drift: drift, DriftNote: driftNote, Repository: repository);

    public static IntegrationLinkRef PullRequest(
        string id,
        string label,
        IntegrationArtifactState state,
        string? title = null,
        string? url = null,
        IntegrationDrift drift = IntegrationDrift.None,
        string? driftNote = null,
        IntegrationRepositoryRef? repository = null) =>
        new(id, IntegrationProvider.GitHub, IntegrationLinkKind.PullRequest, label, title, url,
            ArtifactState: state, SessionState: null, Drift: drift, DriftNote: driftNote, Repository: repository);

    public static IntegrationLinkRef Session(
        string id,
        string label,
        IntegrationProvider provider,
        IntegrationSessionState state,
        string? title = null,
        string? url = null,
        IntegrationDrift drift = IntegrationDrift.None,
        string? driftNote = null,
        IntegrationRepositoryRef? repository = null) =>
        new(id, provider, IntegrationLinkKind.Session, label, title, url,
            ArtifactState: null, SessionState: state, Drift: drift, DriftNote: driftNote, Repository: repository);
}

/// <summary>
/// What one deliberate read of external state produced. State is read on demand, never
/// polled, so a reading carries <paramref name="AsOf"/> rather than claiming to be current.
/// </summary>
/// <param name="AsOf">Already formatted by the host.</param>
/// <param name="InFlight">A read is happening now.</param>
/// <param name="FailureReason">The last read did not finish. Reported as a calm status,
/// never an alert, like being offline (.devbook/design/interaction-guidelines.md#offline).</param>
public sealed record IntegrationReading(
    string? AsOf = null,
    bool InFlight = false,
    string? FailureReason = null)
{
    /// <summary>Nobody has looked yet. The default everywhere, because it is the
    /// truth on the first render of every surface.</summary>
    public static readonly IntegrationReading Never = new();
}

/// <summary>
/// AI-written content held for review, a record and a card of its own because it outlives
/// the act that started it
/// (.devbook/design/content-editing.md#ai-proposals-in-a-document).
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.task.md#ai-work-log — the host maps provider,
/// kind, timestamp, session and an accepted proposal's id onto it.</remarks>
/// <param name="Id">Unique within the view, and what a callback reports.</param>
/// <param name="Kind">What accepting it would do.</param>
/// <param name="Body">What is being suggested.</param>
/// <param name="Provider">Who suggested it, named only when that is outside this
/// application; the product's own AI carries <see cref="IntegrationProvider.None"/>, the
/// default, and is attributed to "AI" alone.</param>
/// <param name="Model">Which model, where the host knows.</param>
/// <param name="SessionId">Lines up with the AI Work Log's <c>session_id</c>.</param>
/// <param name="Timestamp">Already formatted, as everywhere else here.</param>
/// <param name="Original">What it would replace. Optional, because an Answer
/// replaces nothing.</param>
/// <param name="BlockIndex">Anchors a <see cref="AiProposalKind.Rewrite"/> to a
/// block of the view, never a character range.</param>
/// <param name="CommentId">Anchors a <see cref="AiProposalKind.CommentResolution"/>
/// to a comment, so it renders inside that comment rather than against the
/// block.</param>
/// <param name="State">Whether it is still a question.</param>
public sealed record AiProposal(
    string Id,
    AiProposalKind Kind,
    string Body,
    IntegrationProvider Provider = IntegrationProvider.None,
    string? Model = null,
    string? SessionId = null,
    string? Timestamp = null,
    string? Original = null,
    int? BlockIndex = null,
    string? CommentId = null,
    AiProposalState State = AiProposalState.Proposed);
