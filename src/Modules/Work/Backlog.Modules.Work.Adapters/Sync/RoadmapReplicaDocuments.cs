using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// How the two roadmap documents are written on the task feed (local ADR 0018):
/// the kind token each carries, the one id each is stored under, and the title the
/// activity log shows — Work's mapping half (local ADR 0078); the exchange routes both
/// tokens to <c>TaskFeedDocument.Plan</c> and <c>Pace</c>. What a document says, and which copy
/// wins, is Work's, behind <see cref="IRoadmapReplication"/>.
/// <para>
/// The kind tokens and ids are <see cref="TaskFeedKinds"/>'; the phone's
/// <c>TaskFold</c> skips the same two tokens as literals of its own.
/// </para>
/// </summary>
public static class RoadmapReplicaDocuments
{
    /// <summary>
    /// The plan document's kind token since Tasks and Roadmap Planning merged into Work
    /// (local ADR 0073 §10). Read and written — see <see cref="WrittenPlanType"/>.
    /// </summary>
    public const string PlanType = TaskFeedKinds.Plan;

    /// <summary>
    /// The kind token the plan document carried before the rename. Still read: the
    /// replica keeps the copy a device last pushed under it until the plan is next edited,
    /// because a push carrying the same stamp is refused.
    /// </summary>
    public const string LegacyPlanType = TaskFeedKinds.LegacyPlan;

    /// <summary>
    /// The token a push writes, <see cref="PlanType"/>. The rename landed in two steps,
    /// because a build before it knows no <see cref="PlanType"/> — its phone would list the
    /// plan as a task: v0.1.154 read both tokens and wrote <see cref="LegacyPlanType"/>, and
    /// this build, once every paired device ran v0.1.154 or later, writes the new one. The
    /// push mark is keyed by the written token, so a device that last sent the plan under
    /// the old token sends it once more under the new one.
    /// </summary>
    public const string WrittenPlanType = PlanType;

    /// <summary>The kind token the pace document carries.</summary>
    public const string PaceType = TaskFeedKinds.PlanningPace;

    /// <summary>
    /// The plan document's id — the same literal on every device, chosen once and
    /// <b>never to be changed</b>. The replica keys a document by owner and id, so a
    /// build writing the plan under another id would fork it: two plans on the
    /// replica, each device taking whichever it pulled last. The owner partition is
    /// what keeps two people's plans apart, not the id.
    /// </summary>
    public static readonly Guid PlanId = TaskFeedKinds.PlanId;

    /// <summary>The pace document's id, on the same terms as <see cref="PlanId"/>:
    /// never to be changed.</summary>
    public static readonly Guid PaceId = TaskFeedKinds.PaceId;

    /// <summary>Both documents, in the order a push sends them.</summary>
    public static IReadOnlyList<RoadmapReplicaDocument> All { get; } =
        [RoadmapReplicaDocument.Plan, RoadmapReplicaDocument.Pace];

    /// <summary>The document a kind token names, or null for any other kind.
    /// Ordinal, as every other token on the feed is compared.</summary>
    public static RoadmapReplicaDocument? KindOf(string? type) => type switch
    {
        PlanType or LegacyPlanType => RoadmapReplicaDocument.Plan,
        PaceType => RoadmapReplicaDocument.Pace,
        _ => null,
    };

    public static string TypeOf(RoadmapReplicaDocument document) => document switch
    {
        RoadmapReplicaDocument.Plan => WrittenPlanType,
        RoadmapReplicaDocument.Pace => PaceType,
        _ => throw new ArgumentOutOfRangeException(nameof(document)),
    };

    public static Guid IdOf(RoadmapReplicaDocument document) => document switch
    {
        RoadmapReplicaDocument.Plan => PlanId,
        RoadmapReplicaDocument.Pace => PaceId,
        _ => throw new ArgumentOutOfRangeException(nameof(document)),
    };

    /// <summary>What the activity log, and any listing of the feed, calls it.</summary>
    public static string TitleOf(RoadmapReplicaDocument document) => document switch
    {
        RoadmapReplicaDocument.Plan => "Roadmap plan",
        RoadmapReplicaDocument.Pace => "Planning pace",
        _ => throw new ArgumentOutOfRangeException(nameof(document)),
    };

    /// <summary>
    /// The document as a task-shaped change (ADR 0018, Decision §1): its constant id,
    /// its stamp, its kind token, the stored text verbatim as <c>ContentMd</c>, the
    /// Tasks defaults for status and priority so no field but the type is unusual,
    /// and nothing else. Never a tombstone — a cleared plan is an empty plan, sent
    /// like any other.
    /// </summary>
    public static TaskChange ToChange(RoadmapReplicaDocument document, string content, DateTimeOffset updatedAt) =>
        WholeDocumentChange.Of(IdOf(document), TitleOf(document), TypeOf(document), content, updatedAt);
}
