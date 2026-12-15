using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using JSdotNet.Domain.Rules;
using Microsoft.AspNetCore.Http.Metadata;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// How much one caller may send in one request.
/// <para>
/// The numbers live together because they answer one question. Registration is
/// anonymous and mints a fresh owner with no gate (.devbook/arc42/adr/0005 §Identity), so
/// every write surface here is reachable by anybody who can reach the service,
/// and the store behind them is durable and billed per request. Bounding what a
/// single request can carry is the only thing standing between that and an
/// unbounded write; rate limiting the anonymous registration itself is a separate
/// change and a pre-existing surface.
/// </para>
/// </summary>
internal static class SyncRequestLimits
{
    /// <summary>
    /// A push over the cap is refused whole (local ADR 0079;
    /// <c>.devbook/domain/sync/domain.invariants.md</c>): a push carrying more documents than its
    /// feed's cap stores none of them. Each push endpoint answers a violation under this rule's id,
    /// keyed by its feed's field, and <see cref="SyncPublishedCodes"/> publishes it as that feed's
    /// own <c>sync.*_batch_too_large</c> code, the one the clients already read, as a 400.
    /// </summary>
    internal static readonly Guard<(int Carried, int Cap)> PushOverTheCapRefusedWhole =
        Rule.Guard<(int Carried, int Cap)>(
            "sync.change-precedence.push-over-the-cap-refused-whole",
            push => push.Carried <= push.Cap,
            push => $"A push may carry at most {push.Cap} changes; this one carried {push.Carried}.");

    /// <summary>
    /// The most task changes one push may carry.
    /// <para>
    /// The same number the pull clamps a page to, and for the same reason: a
    /// page is a unit of work against the store, and the replica issues one round
    /// trip per element in a sequential loop. The device batches at 200, so this
    /// is not a limit any client of ours meets — it is the bound on the ones that
    /// are not ours.
    /// </para>
    /// </summary>
    internal const int MaximumPushTasks = 500;

    /// <summary>
    /// The most a push body may weigh: 8 MB, which is <see cref="MaximumPushTasks"/>
    /// tasks of around 16 KB each with room to spare, and far below the 30 MB a
    /// caller can otherwise post at a server whose default Kestrel limit is the
    /// only thing in the way.
    /// <para>
    /// The count cap bounds what reaches the store; this bounds what reaches the
    /// parser, which the count cap cannot because the count is not known until
    /// the body has been read.
    /// </para>
    /// </summary>
    internal const long PushBodyBytes = 8L * 1024 * 1024;

    /// <summary>How long a capture's title may be. Generous for a thought typed
    /// on a phone, and nowhere near Cosmos's two-megabyte document ceiling, which
    /// is the failure this keeps off the store.</summary>
    internal const int MaximumCaptureTitle = 4_000;

    /// <summary>How long a capture's source may be. It names where the capture
    /// came from — <c>phone</c>, <c>vscode</c> — so anything longer is not a
    /// source.</summary>
    internal const int MaximumCaptureSource = 100;

    /// <summary>How long the notes beneath a capture's title may be. Several
    /// pages of text typed or pasted on a phone, and still a small fraction of
    /// the two-megabyte document ceiling this keeps off the store.</summary>
    internal const int MaximumCaptureBody = 32_000;

    /// <summary>The most tags one capture may carry. More than anybody types on
    /// a phone; the bound is on callers that are not ours.</summary>
    internal const int MaximumCaptureTags = 20;

    /// <summary>How long one capture tag may be. A tag is a word or two, and
    /// this is the same length as a source, which is also a name.</summary>
    internal const int MaximumCaptureTag = 100;

    /// <summary>How long a capture's person may be — a handle, <c>@alex</c>,
    /// not a sentence.</summary>
    internal const int MaximumCapturePerson = 100;

    /// <summary>The most attachments one capture may name — a slide photo and a
    /// handout are two, and a talk's worth of slides is well under this. The
    /// per-file cap is a setting (<c>SyncAttachmentOptions</c>); this bounds what
    /// one capture document carries about them.</summary>
    internal const int MaximumCaptureAttachments = 20;

    /// <summary>How far ahead of the service's own clock a capture's time may
    /// be. A phone's clock drifts by seconds, not minutes; beyond this it is
    /// set wrong, and a capture from the future would sort above everything
    /// written after it.</summary>
    internal static readonly TimeSpan MaximumCaptureClockSkew = TimeSpan.FromMinutes(15);

    /// <summary>How long before the service's clock a capture's time may be. An
    /// outbox can sit on a phone left in a drawer for months; a capture older
    /// than a year was not made by any outbox, it is a clock reset to its
    /// epoch.</summary>
    internal static readonly TimeSpan MaximumCaptureAge = TimeSpan.FromDays(365);

    /// <summary>How long an attachment's file name may be. Every file system's
    /// own limit on one path segment.</summary>
    internal const int MaximumAttachmentName = 255;

    /// <summary>How long an attachment's content type may be — a media type and
    /// its parameters, never a sentence.</summary>
    internal const int MaximumAttachmentContentType = 255;

    /// <summary>
    /// The most session records one push may carry.
    /// <para>
    /// The same number the pull clamps a page to, and for the same reason: a page
    /// is a unit of work against the store, and the replica issues one round trip
    /// per element in a sequential loop. It was a far looser bound in practice
    /// than the task cap while a record was ten small scalars; now that a record
    /// may carry a thousand intervals, <see cref="MaximumSessionIntervals"/> and
    /// the body limit are what bound the weight, and this still bounds the count.
    /// </para>
    /// </summary>
    internal const int MaximumPushSessions = 500;

    /// <summary>
    /// The most intervals either list on a session record may carry — the wire
    /// contract's own number, <see cref="SessionRecordLimits.IntervalsPerList"/>,
    /// because this is the one bound the pusher has to match exactly rather than
    /// stay under: it truncates to the cap and this refuses above it.
    /// <para>
    /// The arithmetic. An interval is two ISO-8601 timestamps under two property
    /// names, about 96 bytes as JSON; a record's scalars are about 330 bytes. A
    /// record at the cap in both lists is therefore a thousand intervals plus the
    /// scalars, about 96 KB, and it is the only kind of record that comes near
    /// troubling anything. The pusher weighs a batch at 4,000 intervals, about
    /// 450 KB with the records around them — under half of
    /// <see cref="SessionPushBodyBytes"/> — so no batch a client of ours sends
    /// meets that limit. A caller that is not ours can still post five hundred
    /// capped records, about 48 MB, and the body limit is what refuses that before
    /// the parser sees it.
    /// </para>
    /// <para>
    /// Refused rather than trimmed, like every other bound here: a push that
    /// silently kept the first five hundred intervals and answered 200 would leave
    /// the machine believing the rest were stored.
    /// </para>
    /// </summary>
    internal const int MaximumSessionIntervals = SessionRecordLimits.IntervalsPerList;

    /// <summary>
    /// The most a session push body may weigh: 1 MB.
    /// <para>
    /// An eighth of the task limit, and deliberately not the same number. It is
    /// sized for the batches a client of ours sends and not for the worst case
    /// the count cap alone would admit: the pusher splits a batch at two hundred
    /// records or 4,000 intervals, whichever comes first, and the heavier of
    /// those is about 450 KB, so a body larger than this is not a batch our
    /// pusher built however it is framed. The count cap bounds what reaches the
    /// store, this bounds what reaches the parser — which the count cap cannot,
    /// because the count is not known until the body has been read — and
    /// <see cref="MaximumSessionIntervals"/> bounds what one record may cost the
    /// store once it is there.
    /// </para>
    /// </summary>
    internal const long SessionPushBodyBytes = 1L * 1024 * 1024;

    /// <summary>How long a session id may be. Generous for the UUIDs and short
    /// tokens the agents issue, and short enough that it cannot be used to smuggle
    /// content past the whitelist in the one field that has to be free
    /// text.</summary>
    internal const int MaximumSessionId = 200;

    /// <summary>How long an agent kind may be. It names the assistant that ran
    /// the session — <c>claude</c>, <c>copilot</c> — so anything longer is not an
    /// agent kind. It stays a string rather than becoming an enum
    /// (.devbook/arc42/adr/0005 §Storage: no domain logic runs against the replica), and
    /// this length is what a string costs instead.</summary>
    internal const int MaximumAgentKind = 50;

    /// <summary>How long a machine name may be. Above every operating system's
    /// own hostname limit, so a real machine name always fits and a two-megabyte
    /// one is refused as what it is.</summary>
    internal const int MaximumMachineName = 255;

    /// <summary>How long a repository alias may be. An alias, never a path
    /// (.devbook/arc42/adr/0005 §Session records), so it is a short name rather than
    /// something that grows with a directory tree.</summary>
    internal const int MaximumRepositoryAlias = 200;

    /// <summary>How long a branch name may be. Git imposes no limit of its own
    /// worth relying on, and this is well past anything a person types and well
    /// short of anything that would trouble the store.</summary>
    internal const int MaximumBranch = 255;

    /// <summary>How long a session title may be — the pusher's own cut, shared
    /// through <see cref="SessionRecordLimits.TitleLength"/> so the two cannot drift
    /// apart and have every long-titled session refused on every cycle.</summary>
    internal const int MaximumSessionTitle = SessionRecordLimits.TitleLength;

    /// <summary>How long a worktree key may be, on the same shared terms.</summary>
    internal const int MaximumWorktreeKey = SessionRecordLimits.WorktreeKeyLength;

    /// <summary>The most limit hits one record may carry, on the same shared terms.
    /// Refused rather than trimmed, like the interval lists.</summary>
    internal const int MaximumSessionLimitHits = SessionRecordLimits.LimitHitsPerList;

    /// <summary>The most human turns one record may carry, on the same shared terms.
    /// Refused rather than trimmed, like the interval lists.</summary>
    internal const int MaximumSessionHumanTurns = SessionRecordLimits.HumanTurnsPerList;

    /// <summary>How long each token on a limit hit may be — its kind, raw bucket,
    /// overage status and reason — on the same shared terms.</summary>
    internal const int MaximumLimitToken = SessionRecordLimits.LimitTokenLength;

    /// <summary>The most pull requests and model lines a record may carry, and how long
    /// a pull request's repository and URL may be — all on the shared terms.</summary>
    internal const int MaximumPullRequests = SessionRecordLimits.PullRequestsPerList;

    /// <inheritdoc cref="MaximumPullRequests"/>
    internal const int MaximumModels = SessionRecordLimits.ModelsPerList;

    /// <inheritdoc cref="MaximumPullRequests"/>
    internal const int MaximumUrl = SessionRecordLimits.UrlLength;

    /// <inheritdoc cref="MaximumPullRequests"/>
    internal const int MaximumPullRequestRepository = SessionRecordLimits.RepositoryLength;

    /// <summary>
    /// The most annotation changes one push may carry — the same number as the
    /// other two containers, for the same reason: a page is a unit of work
    /// against the store, and the device batches at 200.
    /// </summary>
    internal const int MaximumPushAnnotations = 500;

    /// <summary>
    /// The most an annotation push body may weigh: 4 MB. Every field of an
    /// annotation is bounded below, the body at 8 000 characters and the quote
    /// at 1 000, so a batch of honest remarks comes nowhere near this; only
    /// <see cref="MaximumPushAnnotations"/> remarks with every field at its bound
    /// could, and such a push is refused as too large rather than parsed. The
    /// device batches at 200, well inside it. The count cap bounds what reaches
    /// the store, and this bounds what reaches the parser.
    /// </summary>
    internal const long AnnotationPushBodyBytes = 4L * 1024 * 1024;

    /// <summary>How long a remark's body may be. The field bounds of an
    /// annotation, and the rule that applies them, live in
    /// <see cref="AnnotationRecordLimits"/>, because the desktop runs the same
    /// rule before it pushes: a refusal here takes the whole batch with it, so a
    /// remark the two ends disagreed about would refuse every batch it was in.
    /// This one is named here too because a test of the bound reads it.</summary>
    internal const int MaximumAnnotationBody = AnnotationRecordLimits.BodyLength;

    /// <summary>
    /// The most devbook subject changes one push may carry — the annotation
    /// cap, for its reason; the device batches at 200.
    /// </summary>
    internal const int MaximumPushDevbookSubjects = 500;

    /// <summary>
    /// The most a devbook subject push body may weigh: 4 MB, as for annotations.
    /// Every field of a subject state is bounded in
    /// <see cref="DevbookSubjectRecordLimits"/>, so the count cap bounds what
    /// reaches the store and this bounds what reaches the parser.
    /// </summary>
    internal const long DevbookSubjectPushBodyBytes = 4L * 1024 * 1024;

    /// <summary>
    /// The most factory configuration changes one push may carry: 10, far below the subject
    /// cap, because one record may carry <see cref="FactoryConfigurationRecordLimits.MaxVersions"/>
    /// versions of <see cref="FactoryConfigurationRecordLimits.ConfigurationLength"/> characters
    /// each — about 1.3 million characters at its bound. The desktop batches at 5.
    /// </summary>
    internal const int MaximumPushFactoryConfigurations = 10;

    /// <summary>
    /// The most a factory configuration push body may weigh: 32 MB. Ten records at their bound
    /// are about 13 million characters of configuration; each one is JSON nested in a JSON
    /// string, so every quote in it doubles, and this leaves room for that and the envelopes.
    /// A person's configuration is a few kilobytes, so no batch of ours comes near it; it is the
    /// bound on the callers that are not ours.
    /// </summary>
    internal const long FactoryConfigurationPushBodyBytes = 32L * 1024 * 1024;

    /// <summary>
    /// The most knowledge event changes one push may carry. Lower than the subject cap
    /// because one event document may weigh up to
    /// <see cref="KnowledgeEventRecordLimits.DocumentBytes"/>: this many at that size still
    /// fits <see cref="KnowledgeEventPushBodyBytes"/>. The desktop batches below it.
    /// </summary>
    internal const int MaximumPushKnowledgeEvents = 50;

    /// <summary>The most a knowledge event push body may weigh: 8 MB, which is
    /// <see cref="MaximumPushKnowledgeEvents"/> documents at their bound with room for the
    /// envelopes.</summary>
    internal const long KnowledgeEventPushBodyBytes = 8L * 1024 * 1024;

    /// <summary>
    /// The most notifications one push may carry. Lower than the other containers'
    /// cap because one notification may weigh up to
    /// <see cref="NotificationRecordLimits.DocumentBytes"/>: this many at that size
    /// still fits <see cref="NotificationPushBodyBytes"/>. The desktop batches at 50.
    /// </summary>
    internal const int MaximumPushNotifications = 100;

    /// <summary>The most a notification push body may weigh: 8 MB, which is
    /// <see cref="MaximumPushNotifications"/> notifications at their bound with
    /// room for the envelope.</summary>
    internal const long NotificationPushBodyBytes = 8L * 1024 * 1024;

    /// <summary>The most one reply post may weigh: 64 KB, far above an open answer
    /// at <see cref="NotificationRecordLimits.ReplyTextLength"/> characters.</summary>
    internal const long NotificationReplyBodyBytes = 64L * 1024;

    /// <summary>The most one push registration may weigh: 16 KB, far above an FCM token at
    /// <see cref="NotificationPushLimits.FcmTokenLength"/> characters.</summary>
    internal const long PushRegistrationBodyBytes = 16L * 1024;
}



/// <summary>
/// The size limit a route carries, as endpoint metadata.
/// <para>
/// <c>EndpointRoutingMiddleware</c> is what acts on it, once the route has
/// matched and before the body is read: it puts the number on the server's
/// <c>IHttpMaxRequestBodySizeFeature</c>, and Kestrel answers 413 for anything
/// larger. A server with no such feature logs that it could not, which is what
/// the test host does — so the endpoint test pins the metadata rather than the
/// enforcement.
/// </para>
/// <para>
/// Its own type rather than <c>Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute</c>:
/// that one is also an <c>IFilterFactory</c>, which reads as though the limit
/// were enforced by an MVC filter this pipeline does not have. This says only
/// what it means.
/// </para>
/// </summary>
internal sealed record RequestBodyLimit(long? MaxRequestBodySize) : IRequestSizeLimitMetadata;
