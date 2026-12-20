using System.Globalization;

using Backlog.Modules.Sessions.Abstractions;
using Backlog.UI.Components.Feedback;

namespace Backlog.Modules.Sessions.UI;

/// <summary>One line of a dispatcher's work list: a session request or an answer
/// delivery, as the loop card lists them.</summary>
/// <param name="What">What it is: the plan's tag, the entry, or the question to deliver.</param>
/// <param name="Kind"><c>plan</c>, <c>entry</c>, <c>ship</c> or <c>delivery</c>.</param>
/// <param name="State">Where it stands, in a word.</param>
/// <param name="Tone">The dot beside it.</param>
/// <param name="Title">The full text behind <paramref name="What"/>, for its tooltip.</param>
public sealed record LoopWorkItem(string What, string Kind, string State, FlowStepTone Tone, string? Title = null);

/// <summary>
/// How a loop session reads on screen (local ADR 0094 §12, the design's "Loop session
/// states" artboard): its state as a chip, the line of what it holds, its wake reasons,
/// the four capacity tiles, and its work list. Pure functions, so the pane and its tests
/// say the same words.
/// </summary>
public static class LoopSessionView
{
    /// <summary>A loop state's word.</summary>
    public static string Label(LoopState state) => state switch
    {
        LoopState.Listening => "Listening",
        LoopState.Holding => "Holding",
        LoopState.Stalled => "Stalled",
        _ => "Not running"
    };

    /// <summary>A work item kind in words, for the tooltip on its glyph; an unknown kind
    /// reads as itself.</summary>
    public static string KindTitle(string kind) => kind switch
    {
        "plan" => "Plan request",
        "entry" => "Entry request",
        "ship" => "Ship request",
        "delivery" => "Answer to deliver",
        _ => kind
    };

    /// <summary>The chip's tone slug on the badge tone scale
    /// (<c>.devbook/design/color-scheme.md#badge-and-chip-tones</c>): Listening is live,
    /// Holding quiet — it is waiting on purpose — Stalled an alert and Not running a fault.</summary>
    public static string Tone(LoopState state) => state switch
    {
        LoopState.Listening => "live",
        LoopState.Holding => "quiet",
        LoopState.Stalled => "alert",
        _ => "fault"
    };

    /// <summary>The chip a loop session's row shows before its first check-in.</summary>
    public const string NoCheckIn = "No check-in yet";

    /// <summary>What the person last asked of the loop, as the card says it, or null for nothing.</summary>
    public static string? CommandLine(LoopCommand command) => command switch
    {
        LoopCommand.Pause => "Paused: it does no work and keeps checking in",
        LoopCommand.Resume => "Resume asked",
        LoopCommand.Stop => "Stop asked: it ends its loop at its next check-in",
        _ => null
    };

    /// <summary>
    /// The row's line of what the loop holds. A dispatcher: the requests waiting for it —
    /// or, while the queue is paused, "Queue paused" and how many it holds — the sessions it
    /// started that still work against its limit, and the answers it holds to deliver. The
    /// Brain tender: the notes it has in hand. A project manager: the repository it answers
    /// for. The loop's own Pause leads the line.
    /// </summary>
    /// <param name="loop">The loop as its latest check-in left it.</param>
    /// <param name="waitingRequests">The session requests waiting in the queue; null where
    /// the host composed no queue, and then the line leaves them out.</param>
    /// <param name="limits">The limits its working sessions are held against; the ones the
    /// loop sent with its check-in (local ADR 0094 §13) when null.</param>
    /// <param name="measuredWorking">The dispatched sessions working as the app measured
    /// them (local ADR 0094 §13), so the row and the card's Sessions tile say one number;
    /// null where it measured none, and then the loop's own count stands.</param>
    /// <param name="queuePaused">Whether the person paused the session request queue
    /// (local ADR 0094 §4), so it hands out nothing; the line then reads the count as held,
    /// not waiting. Ignored where <paramref name="waitingRequests"/> is null.</param>
    public static string HeldLine(LoopSession loop, int? waitingRequests, CapacityLimits? limits = null, int? measuredWorking = null, bool queuePaused = false)
    {
        ArgumentNullException.ThrowIfNull(loop);

        limits ??= loop.CheckIn.Limits;

        var held = loop.CheckIn.Held;
        var working = measuredWorking ?? held.Sessions;
        var parts = new List<string>(4);

        if (loop.Command == LoopCommand.Pause) parts.Add("Paused");

        if (loop.CheckIn.Kind == LoopKind.BrainTender)
        {
            parts.Add(held.Notes == 0 ? "No notes in hand" : Count(held.Notes, "note", "notes") + " in hand");
        }
        else if (loop.CheckIn.Kind == LoopKind.ProjectManager)
        {
            // It starts nothing, so it holds no request, slot or delivery: the line names the
            // repository it answers for (local ADR 0094 §16).
            parts.Add(RepositoryLine(loop.CheckIn));
        }
        else
        {
            if (waitingRequests is { } waiting)
            {
                // A paused queue hands out nothing, so its requests wait on the person, not on
                // the dispatcher: say so, and still say how many it holds.
                parts.Add(queuePaused
                    ? "Queue paused · " + Count(waiting, "request", "requests")
                    : Count(waiting, "request", "requests") + " waiting");
            }
            parts.Add($"{working.ToString(CultureInfo.InvariantCulture)} of {limits.Sessions.ToString(CultureInfo.InvariantCulture)} sessions working");
            parts.Add(Count(held.Deliveries, "answer", "answers") + " to deliver");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>When the loop wakes — what the card says under its tiles.</summary>
    public static string WakeLine(LoopCheckIn checkIn)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        var heartbeat = Heartbeat(checkIn.HeartbeatMinutes);

        return checkIn.Kind switch
        {
            LoopKind.BrainTender => $"Wakes on the {heartbeat} heartbeat to file the inbox.",
            LoopKind.ProjectManager => $"Wakes on the {heartbeat} heartbeat to answer, watch and steer its repository's sessions.",
            _ => $"Wakes on a new request, a freed slot, an answer to deliver, or the {heartbeat} heartbeat."
        };
    }

    /// <summary>The repository a project manager answers for: "Project manager of
    /// JSdotNet/Backlog", or "Project manager" for a check-in that named none.</summary>
    public static string RepositoryLine(LoopCheckIn checkIn)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        return string.IsNullOrWhiteSpace(checkIn.Repository) ? "Project manager" : $"Project manager of {checkIn.Repository}";
    }

    /// <summary>"30-minute", "2-hour", "1-day": a heartbeat as an adjective.</summary>
    public static string Heartbeat(int minutes) => minutes switch
    {
        _ when minutes % (24 * 60) == 0 => $"{(minutes / (24 * 60)).ToString(CultureInfo.InvariantCulture)}-day",
        _ when minutes % 60 == 0 => $"{(minutes / 60).ToString(CultureInfo.InvariantCulture)}-hour",
        _ => $"{minutes.ToString(CultureInfo.InvariantCulture)}-minute"
    };

    /// <summary>How long ago a check-in arrived, to the second while it is fresh:
    /// "40 s ago", "12 min ago", "3 h ago", "2 d ago".</summary>
    public static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var elapsed = now - at;

        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;

        return elapsed switch
        {
            { TotalMinutes: < 1 } => $"{(int)elapsed.TotalSeconds} s ago",
            { TotalHours: < 1 } => $"{(int)elapsed.TotalMinutes} min ago",
            { TotalDays: < 1 } => $"{(int)elapsed.TotalHours} h ago",
            _ => $"{(int)elapsed.TotalDays} d ago"
        };
    }

    /// <summary>One capacity tile: its label, its figure, its footnote, and whether its
    /// limit is reached. A null value is a figure this host could not read.</summary>
    public sealed record CapacityTile(string Label, string? Value, string Footnote, bool Held, string TestId);

    /// <summary>The four tiles, in the order sessions, plan usage, CPU, free memory.</summary>
    public static IReadOnlyList<CapacityTile> Tiles(CapacityReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        var held = reading.HeldBy();
        var limits = reading.Limits;

        return
        [
            new(
                "Sessions",
                reading.WorkingSessions is { } working ? $"{working.ToString(CultureInfo.InvariantCulture)} / {limits.Sessions.ToString(CultureInfo.InvariantCulture)}" : null,
                held.Contains(CapacityLimit.Sessions) ? "limit reached" : "working now",
                held.Contains(CapacityLimit.Sessions),
                "loop-capacity-sessions"),
            new(
                "Plan usage",
                Percent(reading.PlanUsagePercent),
                Limit($"limit {Percent(limits.UsagePercent)}", held.Contains(CapacityLimit.Usage)),
                held.Contains(CapacityLimit.Usage),
                "loop-capacity-usage"),
            new(
                "CPU",
                Percent(reading.CpuPercent),
                Limit($"limit {Percent(limits.CpuPercent)}", held.Contains(CapacityLimit.Cpu)),
                held.Contains(CapacityLimit.Cpu),
                "loop-capacity-cpu"),
            new(
                "Free memory",
                reading.FreeMemoryGb is { } free ? $"{Math.Floor(free).ToString(CultureInfo.InvariantCulture)} GB" : null,
                Limit($"needs {limits.MinFreeGb.ToString(CultureInfo.InvariantCulture)} GB", held.Contains(CapacityLimit.Memory)),
                held.Contains(CapacityLimit.Memory),
                "loop-capacity-memory")
        ];
    }

    /// <summary>The app's measurement held against the limits <paramref name="checkIn"/>
    /// sent (local ADR 0094 §13): the same four figures, each loop's own edges. Null where
    /// nothing was measured.</summary>
    public static CapacityReading? AgainstLimits(CapacityReading? measured, LoopCheckIn checkIn)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        return measured is null ? null : measured with { Limits = checkIn.Limits };
    }

    /// <summary>The reading that says what holds a dispatcher: the one the app took at its
    /// check-in, which decided its Holding (local ADR 0094 §13), when that reaches a limit;
    /// else the latest measurement against its limits. Null where neither is there.</summary>
    public static CapacityReading? WhatHolds(LoopCheckIn checkIn, CapacityReading? measured)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        return checkIn.Reading is { HasRoom: false } stored ? stored : AgainstLimits(measured, checkIn);
    }

    /// <summary>
    /// The working sessions a loop's row counts in its held line. While a dispatcher reads
    /// Holding, the count of the reading that says what holds it (<see cref="WhatHolds"/>),
    /// so the held line and the Holding line beside it never disagree; otherwise, or where
    /// that reading did not count them, the latest measurement. Null where neither counted.
    /// </summary>
    public static int? WorkingShown(LoopSessionReading loop, CapacityReading? measured)
    {
        ArgumentNullException.ThrowIfNull(loop);

        return loop is { State: LoopState.Holding, Loop.CheckIn.Kind: LoopKind.Dispatcher }
               && WhatHolds(loop.Loop.CheckIn, measured)?.WorkingSessions is { } holding
            ? holding
            : measured?.WorkingSessions;
    }

    /// <summary>What a Not running dispatcher leaves waiting: "3 requests wait for it."</summary>
    public static string StoppedLine(int waiting) =>
        waiting == 1 ? "1 request waits for it." : $"{waiting.ToString(CultureInfo.InvariantCulture)} requests wait for it.";

    /// <summary>
    /// What holds a Holding dispatcher, in words: each limit reached, with its figure —
    /// "Plan usage is 84%, over the 80% limit." Where the host measured nothing that is
    /// reached, the loop's own word for it stands.
    /// </summary>
    public static string HoldingLine(CapacityReading? reading)
    {
        if (reading is null || reading.HeldBy() is not { Count: > 0 } held)
        {
            return "It holds the waiting requests until a limit leaves room.";
        }

        var limits = reading.Limits;
        var parts = held.Select(limit => limit switch
        {
            CapacityLimit.Sessions => $"{reading.WorkingSessions?.ToString(CultureInfo.InvariantCulture)} of {limits.Sessions.ToString(CultureInfo.InvariantCulture)} sessions are working, the limit",
            CapacityLimit.Usage => $"plan usage is {Percent(reading.PlanUsagePercent)}, over the {Percent(limits.UsagePercent)} limit",
            CapacityLimit.Cpu => $"CPU is {Percent(reading.CpuPercent)}, over the {Percent(limits.CpuPercent)} limit",
            _ => $"free memory is {Math.Floor(reading.FreeMemoryGb ?? 0).ToString(CultureInfo.InvariantCulture)} GB, under the {limits.MinFreeGb.ToString(CultureInfo.InvariantCulture)} GB it keeps"
        });

        var line = string.Join("; ", parts) + ".";

        return char.ToUpperInvariant(line[0]) + line[1..];
    }

    /// <summary>
    /// How many sessions a dispatcher started today: the requests reported Started or
    /// Linked whose session began today in <paramref name="zone"/>. A request carries no
    /// start time of its own, so its session's start is read from the session list, and
    /// the moment it was asked for stands in where the list does not hold that session.
    /// </summary>
    /// <param name="requests">Every session request the queue holds.</param>
    /// <param name="sessionStart">When a session began, by its id; null when unknown.</param>
    /// <param name="now">What "today" is measured from.</param>
    /// <param name="zone">The zone a day is read in: this machine's.</param>
    public static int DispatchedToday(
        IEnumerable<SessionRequest> requests,
        Func<string, DateTimeOffset?> sessionStart,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(sessionStart);
        ArgumentNullException.ThrowIfNull(zone);

        var today = TimeZoneInfo.ConvertTime(now, zone).Date;

        return requests.Count(request =>
            request.State is SessionRequestState.Started or SessionRequestState.Linked
            && TimeZoneInfo.ConvertTime(
                (request.SessionId is { Length: > 0 } session ? sessionStart(session) : null) ?? request.CreatedAt,
                zone).Date == today);
    }

    /// <summary>"3 sessions", "1 session", "none": a dispatcher's day, as its fact reads.</summary>
    public static string DispatchedLabel(int count) => count switch
    {
        0 => "None yet",
        1 => "1 session",
        _ => $"{count.ToString(CultureInfo.InvariantCulture)} sessions"
    };

    /// <summary>A tile's footnote, naming the limit as the one that holds the loop when it
    /// is reached — in words, so the held tile never rests on its edge alone.</summary>
    private static string Limit(string limit, bool reached) => reached ? $"{limit} · reached" : limit;

    /// <summary>
    /// A dispatcher's work list: the session requests still open, in the order the Sessions
    /// queue shows them and the dispatcher takes them (local ADR 0094 §4) — the
    /// Claimed and Started ones first, oldest first, then the Requested ones, a lapsed claim
    /// among them, in queue order (<see cref="SessionRequests.Waiting"/>: the person's rank,
    /// an unranked one last) — then the answer deliveries still to make. A request carries
    /// none of its entry's text (local ADR 0094 §1), so an entry is named by its id and a plan
    /// by its tag.
    /// </summary>
    public static IReadOnlyList<LoopWorkItem> Work(
        IEnumerable<SessionRequest> requests,
        IEnumerable<WaitingQuestion> undelivered,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(undelivered);

        var held = requests as IReadOnlyCollection<SessionRequest> ?? [.. requests];
        var taken = held
            .Where(request => request.StateAt(now) is SessionRequestState.Claimed or SessionRequestState.Started)
            .OrderBy(request => request.CreatedAt);
        var items = new List<LoopWorkItem>();

        foreach (var request in taken.Concat(SessionRequests.Waiting(held, now)))
        {
            var state = request.StateAt(now);
            var (what, title) = request.Kind switch
            {
                SessionRequestKind.Plan =>
                    ($"+{SessionTitles.Bare(request.PlanTag ?? string.Empty)}", $"Plan +{SessionTitles.Bare(request.PlanTag ?? string.Empty)} in {request.Repository}"),
                SessionRequestKind.Ship when request.Ship is { } ship =>
                    ($"{ship.Block} #{ship.PullRequest}", $"{ship.Block} on {request.Repository}#{ship.PullRequest} at {Short(ship.Head)}"),
                _ => ($"Entry {Short(request.EntryId)}", $"Entry {request.EntryId} in {request.Repository}"),
            };

            items.Add(new LoopWorkItem(
                what,
                request.Kind switch
                {
                    SessionRequestKind.Plan => "plan",
                    SessionRequestKind.Ship => "ship",
                    _ => "entry",
                },
                state.ToString(),
                state switch
                {
                    SessionRequestState.Started => FlowStepTone.Done,
                    SessionRequestState.Claimed => FlowStepTone.Active,
                    _ => FlowStepTone.Pending
                },
                title));
        }

        foreach (var question in undelivered.OrderBy(question => question.AskedAt))
        {
            var delivery = question.DeliveryAt(now);

            if (delivery is not (AnswerDeliveryState.Pending or AnswerDeliveryState.Claimed)) continue;

            var text = question.Questions.Count > 0 ? question.Questions[0].Question : "An answer";

            items.Add(new LoopWorkItem(
                text,
                "delivery",
                delivery == AnswerDeliveryState.Claimed ? "Delivering" : "To deliver",
                FlowStepTone.Active,
                $"Answer for session {question.SessionId}: {text}"));
        }

        return items;
    }

    private static string Short(Guid? id) => id is { } value ? value.ToString("N")[..8] : "—";

    private static string Short(string head) => head.Length > 7 ? head[..7] : head;

    private static string? Percent(double? value) =>
        value is { } percent ? $"{Math.Round(percent).ToString(CultureInfo.InvariantCulture)}%" : null;

    private static string Count(int count, string one, string many) =>
        count == 1 ? $"1 {one}" : $"{count.ToString(CultureInfo.InvariantCulture)} {many}";
}
