using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Storage;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sessions;

/// <summary>
/// The "&lt;run&gt; · Approve or revise" question a delivery run asks at Personal Validation,
/// and the recording of its answer as the run's gate decision. The run file keeps it under
/// <c>validationQuestion</c>: the notification's id, when it was asked, how it ended, and
/// whether the gate's current attempt still has to ask (<c>armed</c>). Only what a report
/// itself passes makes it ask: the stage still holds an earlier attempt's links and output.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</remarks>
internal static partial class ValidationQuestions
{
    private const string Key = "validationQuestion";
    private const int MaxTitleLength = 80;
    private const string TitleAsk = "Approve or revise";

    /// <summary>What an attempt held for the project manager keeps for its ask.</summary>
    private static readonly string[] HeldFields = ["heldAt", "heldUntil", "heldHandoff", "heldLinks"];

    /// <summary>The body's bound, in UTF-8 bytes
    /// (<c>.devbook/domain/notifications/domain.invariants.md#invariant-title-and-summary-stay-within-their-bounds</c>).
    /// <see cref="NotificationText.MaxBodyBytes"/>: a body over it is refused, so the handoff is
    /// cut to fit here.</summary>
    internal const int MaxBodyBytes = NotificationText.MaxBodyBytes;

    private const string TruncatedLine = "*This was truncated to fit; the full text is on the run's stages at the desktop.*";

    private const string ApprovedNote = "Approved from a Backlog notification.";
    private const string RejectedNote = "Rejected from a Backlog notification.";
    private const string RevisedNote = "Sent back to revise from a Backlog notification.";

    /// <summary>
    /// What a stage update means for the question: the gate's attempt asks it on its first
    /// report with a handoff, and the gate moving on while it is unanswered closes it,
    /// because it was decided elsewhere, naming who decided. Writes what it did into
    /// <paramref name="run"/>, which the caller saves. Never throws: a question that could
    /// not be asked or closed is logged, and the stage update stands.
    /// </summary>
    /// <param name="output">The handoff text this call passes, or null.</param>
    /// <param name="links">The review links this call passes, or null.</param>
    /// <param name="heldUntil">Until when the sequencer holds the gate for the repository's
    /// project manager (local ADR 0094 §17), or null. While it holds, the attempt stays armed and
    /// keeps the handoff and links for <see cref="AskHeldAsync"/>, and nothing is asked.</param>
    internal static async Task OnStageAsync(
        JsonObject run,
        string stageName,
        string? previousStatus,
        string status,
        string? output,
        IReadOnlyList<DeliveryStageLink>? links,
        string worktree,
        string runId,
        Func<NotificationPublishing?>? notifications,
        ILogger logger,
        ISessionRepositoryResolver? repositories = null,
        Func<ISessionPullRequestStates?>? pullRequests = null,
        TimeProvider? clock = null,
        DateTimeOffset? heldUntil = null,
        CancellationToken cancellationToken = default)
    {
        if (notifications is null || !DeliveryRunStageResolution.IsGate(stageName)) return;

        try
        {
            if (notifications() is not { } port) return;

            var asked = run[Key] as JsonObject;
            var settled = asked is null || Flag(asked, "answered") || Flag(asked, "closed") || Flag(asked, "dismissed");

            if (string.Equals(status, DeliveryStageStatuses.InProgress, StringComparison.Ordinal))
            {
                var entering = !string.Equals(previousStatus, DeliveryStageStatuses.InProgress, StringComparison.Ordinal);

                var pending = string.Equals(Decided(run), "pending", StringComparison.Ordinal);
                var revised = asked is not null && Flag(asked, "answered") && pending;

                // A dismissed question recorded no decision, so a pending approval alone says
                // nothing about it. A revise round the desktop decided since the question went
                // out does — before or after the dismiss, which a phone's outbox may deliver
                // late: its approval was decided since, and is back to pending.
                var redecided = asked is not null
                    && Flag(asked, "dismissed")
                    && pending
                    && DecidedAt(run) is { } decidedAt
                    && Instant(Text(asked, "askedAt")) is { } askedAt
                    && decidedAt > askedAt;

                if (settled && (entering || revised || redecided))
                {
                    if (asked is null)
                    {
                        asked = [];
                        run[Key] = asked;
                    }

                    asked["armed"] = true;
                    foreach (var held in HeldFields) asked.Remove(held);
                }

                var handoff = string.IsNullOrWhiteSpace(output) ? null : output.Trim();
                var shown = links?.Where(link => !string.IsNullOrWhiteSpace(link.Url)).ToList() ?? [];

                if (asked is null || !Flag(asked, "armed") || (handoff is null && shown.Count == 0)) return;

                var now = (clock ?? TimeProvider.System).GetUtcNow();
                if (heldUntil is { } until && until > now)
                {
                    asked["heldAt"] ??= Stamp(now);
                    asked["heldUntil"] = Stamp(until);
                    asked["heldHandoff"] = handoff;
                    asked["heldLinks"] = new JsonArray([.. shown.Select(link => (JsonNode)new JsonObject
                    {
                        ["label"] = link.Label,
                        ["url"] = link.Url,
                        ["description"] = link.Description
                    })]);
                    return;
                }

                // A question about a run whose pull request already merged or closed is moot
                // before it is asked. The attempt stays armed, so a later report asks once the
                // pull request reads open again — or reads as nothing.
                if (await PullRequestsEndedAsync(run, pullRequests, clock ?? TimeProvider.System, logger, runId, cancellationToken).ConfigureAwait(false))
                {
                    PullRequestAlreadyEnded(logger, runId);
                    return;
                }

                var sizes = await PullRequestSizesAsync(run, shown, pullRequests, clock ?? TimeProvider.System, logger, runId, cancellationToken).ConfigureAwait(false);
                var published = await port.Publish.Handle(new PublishNotification.Command(Draft(run, runId, worktree, handoff, shown, repositories, sizes)), cancellationToken).ToIdAsync().ConfigureAwait(false);

                // Nothing follows in this branch, so a refusal that leaves the run as it was ends
                // the step as the early return it replaces did.
                var question = published switch
                {
                    Ok<Guid>(var notificationId) => new JsonObject
                    {
                        ["notificationId"] = notificationId.ToString("D"),
                        ["askedAt"] = Stamp((clock ?? TimeProvider.System).GetUtcNow()),
                        ["answered"] = false,
                        ["closed"] = false,
                        ["armed"] = false
                    },
                    Failure { Error: var error } => NotPublished(error),
                };

                if (question is not null) run[Key] = question;

                JsonObject? NotPublished(Error error)
                {
                    QuestionNotPublished(logger, runId, error.Message);
                    return null;
                }
            }
            else
            {
                if (asked is not null) asked["armed"] = false;

                // An attempt that never asked — held for the project manager, or never given a
                // handoff — leaves nothing to close, and the next visit asks afresh.
                if (asked is not null && Text(asked, "notificationId") is null)
                {
                    run.Remove(Key);
                    return;
                }

                if (!settled && Guid.TryParse(Text(asked!, "notificationId"), out var open))
                {
                    var closed = await port.Close.Handle(new CloseNotification.Command(open, DecidedReason(run)), cancellationToken).ConfigureAwait(false);

                    if (closed is Failure { Error: var firstError })
                    {
                        QuestionNotClosed(logger, runId, firstError.Message);
                    }

                    asked!["closed"] = true;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            AskingOrClosingFailed(logger, exception, runId);
        }
    }

    /// <summary>The hold <paramref name="sequencer"/> reads on the run's gate, or null when it
    /// cannot be read: a hold never read never keeps the question from the person.</summary>
    internal static async Task<DateTimeOffset?> HoldOfAsync(IDeliveryRunSequencer sequencer, string worktree, string runId, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            return await sequencer.ProjectManagerHoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            HoldNotRead(logger, exception, runId);
            return null;
        }
    }

    /// <summary>
    /// Asks the question <see cref="OnStageAsync"/> held back for the project manager, now that
    /// the hold ended with the gate undecided, with the handoff and links the held report carried.
    /// Asks nothing when no question is held, the gate is no longer in progress, or the run's
    /// approval was decided since the hold began — by the project manager, the stand-in or the
    /// desktop. Writes what it did into <paramref name="run"/>, which the caller saves. Answers
    /// whether the held question is settled — asked, or nothing held any more — or false while it
    /// is still held, as after a publish that failed or a pull request read as ended, and while the
    /// run keeps no open question: a stage report that read the hold before it ended may still
    /// hold one back.
    /// </summary>
    internal static async Task<bool> AskHeldAsync(
        JsonObject run,
        string worktree,
        string runId,
        Func<NotificationPublishing?>? notifications,
        ILogger logger,
        ISessionRepositoryResolver? repositories = null,
        Func<ISessionPullRequestStates?>? pullRequests = null,
        TimeProvider? clock = null,
        CancellationToken cancellationToken = default)
    {
        if (!StillHeld(run, out var asked, out var heldAt)) return AskedAndOpen(asked);

        var decided = Decided(run) is { } decision && !string.Equals(decision, "pending", StringComparison.Ordinal);
        if (decided && DecidedAt(run) is { } decidedAt && decidedAt >= heldAt) return true;

        var gate = (run["stages"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(stage =>
            DeliveryRunStageResolution.IsGate(Text(stage, "name"))
            && string.Equals(Text(stage, "status"), DeliveryStageStatuses.InProgress, StringComparison.Ordinal));
        if (gate is null) return true;

        var links = (asked["heldLinks"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(link => new DeliveryStageLink(Text(link, "label"), Text(link, "url"), Text(link, "description")))
            .ToList();

        await OnStageAsync(
            run, Text(gate, "name")!, DeliveryStageStatuses.InProgress, DeliveryStageStatuses.InProgress, Text(asked, "heldHandoff"), links,
            worktree, runId, notifications, logger, repositories, pullRequests, clock, heldUntil: null, cancellationToken).ConfigureAwait(false);

        return !StillHeld(run, out _, out _);
    }

    /// <summary>Whether the run's question was put to the person and waits on an answer. One already
    /// ended may be an earlier visit's.</summary>
    private static bool AskedAndOpen(JsonObject asked) =>
        Text(asked, "notificationId") is not null && !Flag(asked, "answered") && !Flag(asked, "closed") && !Flag(asked, "dismissed");

    /// <summary>Whether the run keeps an armed question held back for the project manager.</summary>
    private static bool StillHeld(JsonObject run, out JsonObject asked, out DateTimeOffset heldAt)
    {
        asked = run[Key] as JsonObject ?? [];
        heldAt = Instant(Text(asked, "heldAt")) ?? default;

        return Flag(asked, "armed") && Instant(Text(asked, "heldAt")) is not null;
    }

    /// <summary>
    /// What <paramref name="answer"/> asks of the run, read without changing it: nothing
    /// (a replay, or an answer to a question the run moved past); a record; or a follow-up
    /// to file after <see cref="ValidationAnswerStep.Gated"/> first, outside the run's gate,
    /// before the record.
    /// </summary>
    internal static ValidationAnswerStep Decide(JsonObject run, NotificationAnswer answer)
    {
        if (!Waiting(run, answer, out var asked)) return ValidationAnswerStep.Nothing;
        if (DesktopDecided(run, asked) || Dismissed(answer)) return ValidationAnswerStep.Record;

        if (Chose(answer, SessionNotificationSubjects.ApproveFollowUpChoice)
            && !string.IsNullOrWhiteSpace(answer.Text)
            && GatedEntryOf(run) is { } gated)
        {
            return new ValidationAnswerStep(ValidationAnswerKind.FileFollowUp, gated);
        }

        return ValidationAnswerStep.Record;
    }

    /// <summary>
    /// Records <paramref name="answer"/> on <paramref name="run"/> as its gate decision, with
    /// the follow-up it filed, and says what happened. Only the answer to the question the
    /// run is waiting on counts, once: a replayed answer, or one to a question the run has
    /// moved past, changes nothing; one the desktop decided first only marks the question
    /// answered; Dismiss writes nothing on the approval and only marks the question dismissed.
    /// </summary>
    internal static ValidationRecord Record(JsonObject run, NotificationAnswer answer, Guid? followUpEntryId = null, TimeProvider? clock = null)
    {
        if (!Waiting(run, answer, out var asked)) return ValidationRecord.Unchanged;

        if (DesktopDecided(run, asked))
        {
            asked["answered"] = true;
            return ValidationRecord.DesktopStands;
        }

        // Not "answered": that flag means a decision was recorded, and a pending approval
        // after one reads as a revise round asking again.
        if (Dismissed(answer))
        {
            asked["dismissed"] = true;

            // When it was withdrawn, for whoever reads the run file; re-asking compares the
            // approval with askedAt instead, because a phone may deliver the dismiss late.
            asked["dismissedAt"] = Stamp((clock ?? TimeProvider.System).GetUtcNow());
            return ValidationRecord.Dismissed;
        }

        if (run["approval"] is not JsonObject approval)
        {
            approval = [];
            run["approval"] = approval;
        }

        var (decision, note, choice) = Decision(answer);

        approval["personalValidation"] = decision;
        approval["decidedAt"] = Stamp(answer.AnsweredAt);
        approval["note"] = note;
        approval["choice"] = choice;
        approval["followUpEntryId"] = followUpEntryId?.ToString("D");
        asked["answered"] = true;

        return ValidationRecord.Recorded;
    }

    /// <summary>
    /// Approve approves; Approve + follow-up approves with the person's words; Revise and
    /// the open answer an older build's question took are a request for changes, a
    /// rejection with those words; Reject rejects with a fixed note, which is how the
    /// orchestrator tells it from Revise — beside the <c>choice</c> it records.
    /// </summary>
    private static (string Decision, string Note, string Choice) Decision(NotificationAnswer answer)
    {
        var words = string.IsNullOrWhiteSpace(answer.Text) ? null : answer.Text.Trim();

        if (Chose(answer, SessionNotificationSubjects.ApproveFollowUpChoice))
        {
            return ("approved", words ?? ApprovedNote, SessionNotificationSubjects.ApproveFollowUpChoice);
        }

        if (Chose(answer, SessionNotificationSubjects.ApproveChoice))
        {
            return ("approved", ApprovedNote, SessionNotificationSubjects.ApproveChoice);
        }

        if (Chose(answer, SessionNotificationSubjects.RejectChoice))
        {
            return ("rejected", RejectedNote, SessionNotificationSubjects.RejectChoice);
        }

        return ("rejected", words ?? (answer.ChoiceIds.Count == 0 ? RejectedNote : RevisedNote), SessionNotificationSubjects.ReviseChoice);
    }

    /// <summary>The entry the run works, as its prompt names it: by id where the entry
    /// marker names one, else by plan and item — or null where it names neither.</summary>
    internal static GatedEntry? GatedEntryOf(JsonObject run) =>
        RunEntryMarkers.In(Text(run, "originalPrompt")) switch
        {
            { EntryId: { } id } => GatedEntry.ById(id),
            { Plan: { } plan, Item: { } item } => GatedEntry.ByPlanItem(plan, item),
            _ => null
        };

    internal static NotificationDraft Draft(
        JsonObject run,
        string runId,
        string worktree,
        string? handoff,
        IReadOnlyList<DeliveryStageLink> links,
        ISessionRepositoryResolver? repositories = null,
        IReadOnlyDictionary<string, SessionPullRequestSize>? sizes = null)
    {
        var title = OneLine(Text(run, "title"));
        if (title.Length == 0) title = runId;

        // An attended run sends no repository, so the worktree's registered clone answers.
        var sent = Text(run, "repo");
        var repository = string.IsNullOrWhiteSpace(sent) ? repositories?.RepositoryOf(worktree) : sent;
        var followUp = GatedEntryOf(run) is not null;

        // The pull request this call passes; else the one the run recorded on any stage —
        // under delivery 1.35.0 there is none yet, and the copy then says so.
        var pulls = links.Where(link => ReviewLinks.Classify(link.Url) is ReviewLinkKind.PullRequest).ToList();
        if (pulls.Count == 0) pulls = [.. RunPullRequests.Of(run).Select(pull => pull.Link)];
        var earlier = EarlierStages(run);

        // The phone opens no loopback or file address, so those stay on the run's own panel.
        // The gate's own links first, then those the stages before it recorded, each address once.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var review = links
            .Concat(earlier.SelectMany(StageLinks))
            .Where(link => ReviewLinks.Classify(link.Url) is ReviewLinkKind.Web && seen.Add(link.Url!))
            .ToList();

        // A Ready stage back to pending after a revise round still holds the earlier attempt's
        // output, so only one that reported this attempt's outcome counts.
        var ready = earlier.FirstOrDefault(IsReady) is { } readyStage
            && Reported(Text(readyStage, "status"))
            && Text(readyStage, "output") is { } said
            && !string.IsNullOrWhiteSpace(said)
            ? Cap(said.Trim(), MaxReadyBytes)
            : null;

        // Every earlier stage that reported how it ended takes a line: one that sent no output
        // says so, so a stage that left no evidence is seen rather than left out.
        var reported = earlier.Where(stage => !IsReady(stage) && Reported(Text(stage, "status"))).ToList();
        var silent = reported.Count(stage => string.IsNullOrWhiteSpace(Text(stage, "output")));
        var digest = reported
            .Select(stage => Cap(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{StageName(stage)} · {Text(stage, "status")}: {(string.IsNullOrWhiteSpace(Text(stage, "output")) ? NoEvidence : OneLine(Text(stage, "output")))}"),
                MaxStageLineBytes))
            .ToList();

        var images = Images(run, worktree);
        var changes = pulls.Select(pull => ChangeLine(pull, sizes)).ToList();

        return new NotificationDraft(
            new NotificationSource(SessionNotificationSubjects.Context, SessionNotificationSubjects.ValidationSourceKey(runId, worktree)),
            new NotificationSubject(SessionNotificationSubjects.Context, SessionNotificationSubjects.Run, runId),
            NotificationKind.Question,
            NotificationSeverity.Info,
            // The origin names the repository, so the title does not repeat it.
            NotificationText.Glance(null, title, TitleAsk, MaxTitleLength),
            Summary(earlier, ready is not null, reported.Count, silent, images.Count, pulls, sizes),
            // Cut with room for the image lines the exchange puts ahead of it, so a cut handoff
            // still ends with the line that says so on every device.
            Body(handoff, pulls, review, ready, digest, NotificationImage.ReferenceBytes(images), changes, images.Count == 0),
            new AnswerSpec(
                [
                    new AnswerChoice(SessionNotificationSubjects.ApproveChoice, "Approve", AnswerChoiceStyle.Primary),
                    .. followUp
                        ? [new AnswerChoice(SessionNotificationSubjects.ApproveFollowUpChoice, "Approve + follow-up", TakesText: true, Placeholder: "What should the follow-up do?")]
                        : Array.Empty<AnswerChoice>(),
                    // No Reject: that is decided at the desktop. A Reject an earlier build's
                    // question offered still records (Decision).
                    new AnswerChoice(SessionNotificationSubjects.ReviseChoice, "Revise", TakesText: true, Placeholder: "What should change?"),
                    new AnswerChoice(SessionNotificationSubjects.DismissChoice, "Dismiss", Quiet: true)
                ]),
            // The title names the run, so the place is the repository alone and the card does
            // not print the run twice.
            Origin: NotificationOrigin.Fit(NotificationOrigins.ClaudeCode, repository, via: NotificationOrigins.AgentSession),
            Images: images.Count > 0 ? images : null);
    }

    /// <summary>
    /// The screenshots the question opens with, newest stage report first and within a stage the
    /// reverse of the order sent; each file once, at most <see cref="NotificationImage.MaxImages"/>,
    /// and empty where none qualifies. A path must stay inside <paramref name="worktree"/> as
    /// spelled and as resolved, so neither a network path nor a link out is looked at. Each file
    /// is read by a stat only.
    /// </summary>
    /// <remarks>Decision: local ADR 0039 §7</remarks>
    internal static IReadOnlyList<NotificationImage> Images(JsonObject run, string worktree)
    {
        if (run["stages"] is not JsonArray stages || string.IsNullOrWhiteSpace(worktree)) return [];

        string root;
        string realRoot;
        try
        {
            var full = Path.GetFullPath(worktree);
            root = Path.TrimEndingDirectorySeparator(full) + Path.DirectorySeparatorChar;

            if (LocalPaths.RealPath(full) is not { } real) return [];
            realRoot = Path.TrimEndingDirectorySeparator(real) + Path.DirectorySeparatorChar;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return [];
        }

        var newestFirst = stages
            .Select((node, index) => (Stage: node as JsonObject, Index: index))
            .Where(stage => stage.Stage is not null)
            .OrderByDescending(stage => Instant(Text(stage.Stage!, "completedAt")) ?? Instant(Text(stage.Stage!, "startedAt")) ?? DateTimeOffset.MinValue)
            .ThenByDescending(stage => stage.Index);

        var images = new List<NotificationImage>(NotificationImage.MaxImages);
        var seen = new HashSet<string>(LocalPaths.Comparer);

        foreach (var (stage, _) in newestFirst)
        {
            if (stage!["scenarios"] is not JsonArray scenarios) continue;

            foreach (var scenario in scenarios.Reverse().OfType<JsonObject>())
            {
                if (scenario["evidence"] is not JsonArray evidence) continue;

                foreach (var sent in evidence.Reverse())
                {
                    if (sent is not JsonValue value || !value.TryGetValue<string>(out var relative) || string.IsNullOrWhiteSpace(relative)) continue;
                    if (Image(root, realRoot, relative.Trim()) is not { } image || !seen.Add(image.Path)) continue;

                    images.Add(image);
                    if (images.Count == NotificationImage.MaxImages) return images;
                }
            }
        }

        return images;
    }

    /// <summary>The screenshot at <paramref name="sent"/> under <paramref name="root"/>, as the file
    /// it really is under <paramref name="realRoot"/>; or null for a path outside either, a type
    /// off the list or a name a notification refuses — of the sent path or the real file — or a
    /// file absent, empty or past its bound.</summary>
    private static NotificationImage? Image(string root, string realRoot, string sent)
    {
        // A cheap first look, so evidence that is no image is never looked at on disk.
        if (NotificationImage.ContentTypeFor(sent) is null) return null;

        try
        {
            // As spelled first: a sent network path stops here, before any stat reaches it.
            var path = Path.GetFullPath(Path.Combine(root, sent));
            if (!path.StartsWith(root, LocalPaths.Comparison)) return null;

            if (LocalPaths.RealPath(path) is not { } real || !real.StartsWith(realRoot, LocalPaths.Comparison)) return null;

            var file = new FileInfo(real);
            if (NotificationImage.ContentTypeFor(file.Name) is not { } contentType || !NotificationImage.IsAllowedName(file.Name)) return null;
            if (!file.Exists || file.Length is <= 0 or > NotificationImage.MaxBytes) return null;

            // Named in the one spelling a later read holds the opened file's real path to (local
            // ADR 0039 §8): on Windows the file system's own, which a subst drive or a short name
            // does not change.
            return LocalPaths.CanonicalPath(real) is { } stored ? new NotificationImage(file.Name, contentType, file.Length, stored) : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What a stage line says for a stage that reported how it ended and sent no output.</summary>
    internal const string NoEvidence = "No evidence was reported.";

    /// <summary>The line the Stages section ends with when no stage sent a screenshot.</summary>
    internal const string NoScreenshotsLine = "*No screenshots were reported: nothing on this run was verified on screen.*";

    /// <summary>The summary's bound, in characters, as a notification takes it.</summary>
    private const int SummaryBound = 180;

    /// <summary>
    /// The decision state in one line within the summary's bound: whether Ready reported, how
    /// many earlier stages reported and how many of them without evidence, Verify's status,
    /// how many screenshots, and the pull request's size where it was read — so the card says
    /// at a glance what the person is deciding on.
    /// </summary>
    private static string Summary(
        List<JsonObject> earlier,
        bool ready,
        int reported,
        int silent,
        int screenshots,
        IReadOnlyList<DeliveryStageLink> pulls,
        IReadOnlyDictionary<string, SessionPullRequestSize>? sizes)
    {
        var parts = new List<string>
        {
            ready ? "Ready reported" : "Ready not reported",
            silent > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{reported} stages, {silent} without evidence")
                : string.Create(CultureInfo.InvariantCulture, $"{reported} stages")
        };

        if (earlier.FirstOrDefault(stage => string.Equals(Text(stage, "name")?.Trim(), "Verify", StringComparison.OrdinalIgnoreCase)) is { } verify
            && Reported(Text(verify, "status")))
        {
            parts.Add("Verify " + Text(verify, "status"));
        }

        parts.Add(screenshots switch
        {
            0 => "no screenshots",
            1 => "1 screenshot",
            _ => string.Create(CultureInfo.InvariantCulture, $"{screenshots} screenshots")
        });

        var read = pulls.Select(pull => sizes?.GetValueOrDefault(pull.Url!)).OfType<SessionPullRequestSize>().ToList();
        if (read.Count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"+{read.Sum(size => size.Additions)} −{read.Sum(size => size.Deletions)} lines"));
        }

        var line = string.Join(" · ", parts) + (pulls.Count > 0
            ? ". Approving marks the pull request ready; it may then merge by itself."
            : ". The pull request is still opened at the desktop.");

        return line.Length <= SummaryBound ? line : line[..(SummaryBound - 1)].TrimEnd() + "…";
    }

    /// <summary>One Changes line: the pull request and the lines it adds and removes, or that
    /// its size was not read and its files are on the pull request.</summary>
    private static string ChangeLine(DeliveryStageLink pull, IReadOnlyDictionary<string, SessionPullRequestSize>? sizes) =>
        sizes?.GetValueOrDefault(pull.Url!) is { } size
            ? string.Create(CultureInfo.InvariantCulture, $"- {PullRequestLabel(pull)}: +{size.Additions} −{size.Deletions} lines")
            : $"- {PullRequestLabel(pull)}: size not read; its files are on the pull request.";

    /// <summary>
    /// The size of each pull request the question shows — the gate's own, else those the run
    /// recorded — keyed by the address shown, read together within
    /// <see cref="PullRequestReadBudget"/>. What was read before a failure or the budget ran
    /// out is kept; the rest reads as not read.
    /// </summary>
    private static async Task<IReadOnlyDictionary<string, SessionPullRequestSize>> PullRequestSizesAsync(
        JsonObject run,
        IReadOnlyList<DeliveryStageLink> shown,
        Func<ISessionPullRequestStates?>? pullRequests,
        TimeProvider clock,
        ILogger logger,
        string runId,
        CancellationToken cancellationToken)
    {
        var sizes = new Dictionary<string, SessionPullRequestSize>(StringComparer.Ordinal);
        if (pullRequests?.Invoke() is not { } port) return sizes;

        var pulls = shown.Where(link => ReviewLinks.Classify(link.Url) is ReviewLinkKind.PullRequest).ToList();
        if (pulls.Count == 0) pulls = [.. RunPullRequests.Of(run).Select(pull => pull.Link)];

        using var budget = new CancellationTokenSource(PullRequestReadBudget, clock);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);

        try
        {
            foreach (var pull in pulls)
            {
                if (ReviewLinks.PullRequestOf(pull.Url) is not { } named) continue;

                var size = await port.SizeAsync(named.Repository, named.Number, bounded.Token)
                    .WaitAsync(bounded.Token)
                    .ConfigureAwait(false);

                if (size is not null) sizes[pull.Url!] = size;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            PullRequestSizeNotRead(logger, exception, runId);
        }

        return sizes;
    }

    /// <summary>The Ready section's bound, in UTF-8 bytes: room enough for its open items, and
    /// short of the body's bound, so a long Ready output never pushes the handoff out.</summary>
    internal const int MaxReadyBytes = 8 * 1024;

    /// <summary>One stage line's bound, in UTF-8 bytes.</summary>
    internal const int MaxStageLineBytes = 600;

    /// <summary>A stage name's bound on its line, in UTF-8 bytes: the line is cut from its end, so
    /// a name this short always leaves the status and the start of the output on it.</summary>
    private const int MaxStageNameBytes = 120;

    /// <summary>The line that opens the stages' fence. Its language, and the line shape
    /// <c>Name · status: output</c> inside it, are what the notification cards read to draw the
    /// stages as steps (<c>RunStagesFence</c> in <c>Backlog.UI.Components</c>).</summary>
    private const string StagesFenceOpen = "```run-stages";

    private const string StagesFenceClose = "```";

    /// <summary>The stages before the gate, in run order — the gate's own attempt and what
    /// follows it say nothing yet about this one. Empty without a gate.</summary>
    private static List<JsonObject> EarlierStages(JsonObject run)
    {
        var stages = (run["stages"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var gate = stages.FindIndex(stage => DeliveryRunStageResolution.IsGate(Text(stage, "name")));

        return gate < 0 ? [] : stages[..gate];
    }

    /// <summary>The Ready stage, which a flow runs just before the gate to list what the person
    /// should look at; no stage-name constant names it, so it is read by name.</summary>
    private static bool IsReady(JsonObject stage) =>
        string.Equals(Text(stage, "name")?.Trim(), "Ready", StringComparison.OrdinalIgnoreCase);

    /// <summary>The stage's name as its line opens with it: one line, capped, and without the
    /// marks that would make the line read as a code fence.</summary>
    private static string StageName(JsonObject stage)
    {
        var name = OneLine(Text(stage, "name")).TrimStart('`', '~', ' ');

        return name.Length == 0 ? "Stage" : Cap(name, MaxStageNameBytes);
    }

    /// <summary>Whether a stage reported how it ended: done, skipped (its reason in the output)
    /// or blocked. A pending or running stage has nothing to say yet.</summary>
    private static bool Reported(string? status) =>
        status is DeliveryStageStatuses.Done or DeliveryStageStatuses.Skipped or DeliveryStageStatuses.Blocked;

    private static IEnumerable<DeliveryStageLink> StageLinks(JsonObject stage) =>
        (stage["links"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(link => new DeliveryStageLink(Text(link, "label"), Text(link, "url"), Text(link, "description")));

    /// <summary>The text when it fits <paramref name="bound"/> bytes; otherwise cut on a
    /// character boundary and ended with "…" within them.</summary>
    private static string Cap(string text, int bound)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= bound) return text;

        const string ellipsis = "…";

        return Within(bytes, bound - Encoding.UTF8.GetByteCount(ellipsis)).TrimEnd() + ellipsis;
    }

    /// <summary>
    /// The question as Markdown: the pull request; the review links any device can open;
    /// the Ready output under <c>## Ready</c> (cut to <see cref="MaxReadyBytes"/>); a
    /// <c>run-stages</c> fence under <c>## Stages</c>, one line per earlier stage (cut to
    /// <see cref="MaxStageLineBytes"/>); then the handoff (<see cref="HandoffText"/>). The
    /// whole is cut to <see cref="MaxBodyBytes"/> with a closing line, closing the fence first.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</remarks>
    private static string Body(
        string? handoff,
        IReadOnlyList<DeliveryStageLink> pulls,
        IReadOnlyList<DeliveryStageLink> links,
        string? ready,
        IReadOnlyList<string> stages,
        int headroom = 0,
        IReadOnlyList<string>? changes = null,
        bool noScreenshots = false)
    {
        var body = new StringBuilder();
        var fence = (Start: 0, End: 0);

        if (pulls.Count > 0)
        {
            body.Append("## Pull request\n\n");
            foreach (var pull in pulls) AppendLink(body, pull, PullRequestLabel(pull));
        }

        if (changes is { Count: > 0 })
        {
            body.Append("\n## Changes\n\n");
            foreach (var line in changes) body.Append(line).Append('\n');
        }

        if (links.Count > 0)
        {
            if (body.Length > 0) body.Append('\n');
            body.Append("## Review links\n\n");

            foreach (var link in links)
            {
                AppendLink(body, link, string.IsNullOrWhiteSpace(link.Label) ? link.Url! : OneLine(link.Label));
            }
        }

        if (ready is not null)
        {
            if (body.Length > 0) body.Append('\n');
            body.Append("## Ready\n\n").Append(ready).Append('\n');
        }

        if (stages.Count > 0 || noScreenshots)
        {
            if (body.Length > 0) body.Append('\n');
            body.Append("## Stages\n\n");
            if (stages.Count > 0)
            {
                var start = body.Length;
                body.Append(StagesFenceOpen).Append('\n');
                foreach (var line in stages) body.Append(line).Append('\n');
                body.Append(StagesFenceClose);
                fence = (start, body.Length);
                body.Append('\n');
            }

            if (noScreenshots) body.Append(stages.Count > 0 ? "\n" : string.Empty).Append(NoScreenshotsLine).Append('\n');
        }

        if (handoff is not null)
        {
            if (body.Length > 0) body.Append('\n');
            body.Append("## Handoff\n\n").Append(HandoffText.Structure(handoff)).Append('\n');
        }

        return Fit(body.ToString(), MaxBodyBytes - headroom, fence);
    }

    /// <summary>One list line: the link and its description.</summary>
    private static void AppendLink(StringBuilder body, DeliveryStageLink link, string label)
    {
        body.Append(CultureInfo.InvariantCulture, $"- [{label}]({link.Url})");
        if (!string.IsNullOrWhiteSpace(link.Description)) body.Append(CultureInfo.InvariantCulture, $" — {OneLine(link.Description)}");
        body.Append('\n');
    }

    private static string PullRequestLabel(DeliveryStageLink pull) =>
        !string.IsNullOrWhiteSpace(pull.Label) ? OneLine(pull.Label)
        : ReviewLinks.PullRequestOf(pull.Url) is { } named ? string.Create(CultureInfo.InvariantCulture, $"PR #{named.Number}")
        : pull.Url!;

    /// <summary>How long the gate waits on the run's pull requests, all of them together. It
    /// runs inside the run's gate, which other writers wait on, so it is bounded; the reads go
    /// through Repositories' cache, so it is usually instant.</summary>
    internal static readonly TimeSpan PullRequestReadBudget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Whether every pull request the run recorded reads merged or closed
    /// (<see cref="RunPullRequests"/>, the set the Sessions probe reads too). False without the
    /// port, without a recorded pull request, or as soon as one reads open or as nothing, the
    /// reads together outlast <see cref="PullRequestReadBudget"/>, or one fails: the question
    /// is then asked as before.
    /// </summary>
    private static async Task<bool> PullRequestsEndedAsync(
        JsonObject run,
        Func<ISessionPullRequestStates?>? pullRequests,
        TimeProvider clock,
        ILogger logger,
        string runId,
        CancellationToken cancellationToken)
    {
        var recorded = RunPullRequests.Of(run);
        if (recorded.Count == 0 || pullRequests?.Invoke() is not { } port) return false;

        using var budget = new CancellationTokenSource(PullRequestReadBudget, clock);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);

        try
        {
            return await RunPullRequests.EndAsync(recorded, port, bounded.Token).ConfigureAwait(false) is not null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (budget.IsCancellationRequested)
            {
                PullRequestReadOutlastedBudget(logger, exception, runId);
            }
            else
            {
                PullRequestReadFailed(logger, exception, runId);
            }

            return false;
        }
    }

    /// <summary>The body as it is when it fits <paramref name="bound"/> bytes; otherwise cut on a
    /// character boundary so that, with the truncation line, it is within them. A cut inside
    /// <paramref name="fence"/> — where the stages' fence starts and ends, the only one
    /// <see cref="Body"/> writes itself — falls back to the last whole stage line and closes the
    /// fence, or leaves the fence out when no line is whole: an open fence would swallow the
    /// truncation line, and half a line is no stage.</summary>
    private static string Fit(string body, int bound, (int Start, int End) fence)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        if (bytes.Length <= bound) return body;

        const string tail = "\n\n" + TruncatedLine;
        const string close = "\n" + StagesFenceClose;
        var room = bound - Encoding.UTF8.GetByteCount(tail);
        var kept = Within(bytes, room);

        if (kept.Length > fence.Start && kept.Length < fence.End)
        {
            var lastBreak = Within(bytes, room - Encoding.UTF8.GetByteCount(close)).LastIndexOf('\n');
            kept = lastBreak > fence.Start + StagesFenceOpen.Length ? body[..lastBreak] + close : body[..fence.Start];
        }

        return kept.TrimEnd() + tail;
    }

    /// <summary>The start of UTF-8 text that fits <paramref name="room"/> bytes, cut on a
    /// character boundary.</summary>
    private static string Within(byte[] bytes, int room)
    {
        // Back off to the start of a UTF-8 sequence: a continuation byte is 10xxxxxx.
        while (room > 0 && (bytes[room] & 0xC0) == 0x80) room--;

        return Encoding.UTF8.GetString(bytes, 0, room);
    }

    private static bool Waiting(JsonObject run, NotificationAnswer answer, out JsonObject asked)
    {
        asked = run[Key] as JsonObject ?? [];

        return run[Key] is JsonObject
            && Guid.TryParse(Text(asked, "notificationId"), out var waiting)
            && waiting == answer.NotificationId
            && !Flag(asked, "answered")
            && !Flag(asked, "dismissed");
    }

    private static bool Dismissed(NotificationAnswer answer) =>
        Chose(answer, SessionNotificationSubjects.DismissChoice);

    /// <summary>Decided at the desktop after the question went out: that decision stands.</summary>
    private static bool DesktopDecided(JsonObject run, JsonObject asked) =>
        run["approval"] is JsonObject approval
        && Instant(Text(approval, "decidedAt")) is { } decidedAt
        && Instant(Text(asked, "askedAt")) is { } askedAt
        && decidedAt > askedAt
        && !string.Equals(Text(approval, "personalValidation"), "pending", StringComparison.Ordinal);

    private static bool Chose(NotificationAnswer answer, string choice) =>
        answer.ChoiceIds.Contains(choice, StringComparer.Ordinal);

    private static string OneLine(string? text) => NotificationText.OneLine(text);

    private static string? Decided(JsonObject run) =>
        run["approval"] is JsonObject approval ? Text(approval, "personalValidation") : null;

    /// <summary>Who decided, as the approval's note opens: <c>by: project-manager</c> or
    /// <c>by: stand-in, delegated</c> is the project manager, any other <c>by: stand-in</c> the
    /// stand-in, and anything else the person at the desktop.</summary>
    private static string DecidedReason(JsonObject run)
    {
        var note = run["approval"] is JsonObject approval ? Text(approval, "note")?.TrimStart() : null;

        if (Opens("by: project-manager") || Opens("by: stand-in, delegated")) return SessionNotificationSubjects.ValidationDecidedByProjectManagerReason;

        return Opens("by: stand-in") ? SessionNotificationSubjects.ValidationDecidedByStandInReason : SessionNotificationSubjects.ValidationDecidedReason;

        bool Opens(string by) => note?.StartsWith(by, StringComparison.OrdinalIgnoreCase) == true;
    }

    private static DateTimeOffset? DecidedAt(JsonObject run) =>
        run["approval"] is JsonObject approval ? Instant(Text(approval, "decidedAt")) : null;

    private static string Stamp(DateTimeOffset at) =>
        at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset? Instant(string? stamp) =>
        DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    private static bool Flag(JsonObject owner, string name) =>
        owner[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static string? Text(JsonObject owner, string name) =>
        owner[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [LoggerMessage(Level = LogLevel.Debug, Message = "The run {Run}'s pull request already ended; its validation question is not asked.")]
    private static partial void PullRequestAlreadyEnded(ILogger logger, string run);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The project manager's hold on run {Run}'s gate could not be read; its validation question is asked.")]
    private static partial void HoldNotRead(ILogger logger, Exception exception, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The validation question about run {Run} was not published: {Error}")]
    private static partial void QuestionNotPublished(ILogger logger, string run, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The validation question about run {Run} was not closed: {Error}")]
    private static partial void QuestionNotClosed(ILogger logger, string run, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Asking or closing the validation question about run {Run} failed; the stage update stands.")]
    private static partial void AskingOrClosingFailed(ILogger logger, Exception exception, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Reading the pull requests of run {Run} outlasted the gate's budget; its validation question is asked.")]
    private static partial void PullRequestReadOutlastedBudget(ILogger logger, Exception exception, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Reading the size of run {Run}'s pull requests failed or outlasted the budget; the question says it was not read.")]
    private static partial void PullRequestSizeNotRead(ILogger logger, Exception exception, string run);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Reading the pull requests of run {Run} failed; its validation question is asked.")]
    private static partial void PullRequestReadFailed(ILogger logger, Exception exception, string run);
}

/// <summary>What an answer asks of the run, decided under its gate.</summary>
internal enum ValidationAnswerKind
{
    /// <summary>A replay, or an answer to a question the run moved past.</summary>
    Nothing,

    /// <summary>Record it now.</summary>
    Record,

    /// <summary>File the follow-up first, outside the run's gate, then record.</summary>
    FileFollowUp
}

/// <summary>What an answer asks of the run, the gated entry a follow-up is filed after, and —
/// once a <see cref="ValidationAnswerKind.Record"/> step was recorded — what recording it did.</summary>
internal sealed record ValidationAnswerStep(ValidationAnswerKind Kind, GatedEntry? Gated = null, ValidationRecord? Recorded = null)
{
    internal static readonly ValidationAnswerStep Nothing = new(ValidationAnswerKind.Nothing);
    internal static readonly ValidationAnswerStep Record = new(ValidationAnswerKind.Record);
}

/// <summary>What recording an answer did to the run.</summary>
internal enum ValidationRecord
{
    /// <summary>Nothing: a replay, or a question the run moved past.</summary>
    Unchanged,

    /// <summary>The desktop decided after the question went out; the question is only
    /// marked answered.</summary>
    DesktopStands,

    /// <summary>The answer is the run's gate decision.</summary>
    Recorded,

    /// <summary>Dismissed: the question is withdrawn and no decision is recorded.</summary>
    Dismissed
}
