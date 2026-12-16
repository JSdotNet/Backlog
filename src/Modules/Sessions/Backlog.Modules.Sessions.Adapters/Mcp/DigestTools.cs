using System.ComponentModel;
using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Adapters.Mcp;

/// <summary>
/// <c>record_digest</c> and <c>list_digest</c>, the project managers' digest (local ADR 0080 §2
/// step 9): a project manager records what its tick did that no Backlog call carries — a steer
/// sent to its session's terminal, a review verdict with the merge order then, a gate it passed
/// to the person, a follow-up — and reads its digest back; the orchestrator reads the last merge
/// order from it for its mend (local ADR 0038 §6). An answer and a delegated gate decision are
/// never written here: the app reads them from the <c>answer_question</c> and <c>decide_gate</c>
/// call that gave them, so no line claims a decision no call made.
/// <para>
/// A project manager's grant reaches both for its own repository alone, held to it by the call
/// filter as every tool on its list is.
/// </para>
/// </summary>
/// <param name="digest">The digest; null where the host composed none, and then both refuse.</param>
/// <param name="clock">What "now" is; optional so a test can pin it.</param>
[McpServerToolType]
public sealed class DigestTools(IProjectManagerDigest? digest = null, TimeProvider? clock = null)
{
    internal const string RecordDigest = "record_digest";
    internal const string ListDigest = "list_digest";

    private const int MaxText = 2000;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>The zone "today" is read in: the person's, as the dispatcher's count reads it.</summary>
    internal TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    [McpServerTool(Name = RecordDigest, Title = "Record a project manager's step in its digest", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "A project manager records one step of its tick in its repository's digest, the one its loop card shows the "
        + "person: kind 'steer' (a message sent to a stuck session's terminal), 'verdict' (a review verdict for a pull "
        + "request's head commit, with pullRequest, head and the mergeOrder then), 'gate-to-person' (a gate it passed to "
        + "the person, and why) or 'follow-up' (a blocked run followed up with a proposal). An answer and a gate it "
        + "approved are recorded from the answer_question and decide_gate call itself, never here. Calling it twice "
        + "records two lines.")]
    public async Task<DigestEntryPayload> RecordDigestAsync(
        [Description("The project manager's repository, in owner/name form, e.g. JSdotNet/Backlog.")]
        string repository,
        [Description("'steer', 'verdict', 'gate-to-person' or 'follow-up'.")]
        string kind,
        [Description("What it was about: the session steered, the pull request and head ('#12@abc1234'), the gate and its run, or the run followed up.")]
        string subject,
        [Description("What it did: the message sent, the verdict, why the gate went to the person, or the proposal.")]
        string decision,
        [Description("Optional. The line of the entry, plan or chapter that settled it.")]
        string? note = null,
        [Description("A verdict's pull request number; refused for the other kinds.")]
        int? pullRequest = null,
        [Description("A verdict's head commit; refused for the other kinds.")]
        string? head = null,
        [Description("Optional, a verdict's only: the open pull request numbers in the order to merge them, as the verdict left it.")]
        int[]? mergeOrder = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var store = Store();
        var named = RepositoryOrRefuse(repository);
        var recorded = ProjectManagers.KindOf(kind) is { } known && ProjectManagers.RecordedKinds.Contains(known)
            ? known
            : throw McpFailure.From(Error.Validation(
                "digest.kind",
                $"kind must be 'steer', 'verdict', 'gate-to-person' or 'follow-up', not '{kind}': an answer and a gate decision are recorded from their own call."));

        var what = TextOrRefuse(subject, nameof(subject));
        var said = TextOrRefuse(decision, nameof(decision));
        var settled = string.IsNullOrWhiteSpace(note) ? null : TextOrRefuse(note, nameof(note));

        if (recorded == ProjectManagerDigestKind.Verdict)
        {
            if (pullRequest is not > 0) throw Refused("digest.verdict", "a verdict names its pullRequest, a number above 0.");
            if (string.IsNullOrWhiteSpace(head)) throw Refused("digest.verdict", "a verdict names the head commit it was given for.");
            if (mergeOrder is { } order && order.Any(number => number <= 0)) throw Refused("digest.verdict", "mergeOrder holds pull request numbers above 0.");
        }
        else if (pullRequest is not null || head is not null || mergeOrder is not null)
        {
            throw Refused("digest.verdict", "pullRequest, head and mergeOrder are a verdict's alone.");
        }

        var entry = new ProjectManagerDigestEntry(
            Guid.NewGuid(),
            named,
            recorded,
            _clock.GetUtcNow(),
            what,
            said,
            settled,
            recorded == ProjectManagerDigestKind.Verdict ? pullRequest : null,
            recorded == ProjectManagerDigestKind.Verdict ? head!.Trim() : null,
            recorded == ProjectManagerDigestKind.Verdict ? mergeOrder?.ToList() : null);

        await store.AppendAsync(entry, cancellationToken).ConfigureAwait(false);

        return DigestEntryPayload.From(entry);
    }

    [McpServerTool(Name = ListDigest, Title = "Read a project manager's digest", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "The project managers' digest, oldest first: every answer, gate decided or passed to the person, steer, review "
        + "verdict and follow-up, each with what settled it. By default the person's today, in this machine's local time; "
        + "since (an ISO instant) reads from then to now. repository narrows it to one project manager's — a project "
        + "manager's grant must name its own; kind to one kind. mergeOrder is the merge order the newest verdict listed "
        + "carried, or null. Read-only.")]
    public async Task<DigestPayload> ListDigestAsync(
        [Description("Optional. The repository in owner/name form; every repository's when left out.")]
        string? repository = null,
        [Description("Optional. Only this kind: 'answer', 'gate-decision', 'steer', 'verdict', 'gate-to-person' or 'follow-up'.")]
        string? kind = null,
        [Description("Optional. An ISO 8601 instant to read from, up to now; today, local time, when left out.")]
        string? since = null,
        CancellationToken cancellationToken = default)
    {
        var store = Store();
        var named = string.IsNullOrWhiteSpace(repository) ? null : RepositoryOrRefuse(repository);
        var only = string.IsNullOrWhiteSpace(kind)
            ? (ProjectManagerDigestKind?)null
            : ProjectManagers.KindOf(kind) ?? throw Refused(
                "digest.kind",
                $"kind must be 'answer', 'gate-decision', 'steer', 'verdict', 'gate-to-person' or 'follow-up', not '{kind}'.");

        var now = _clock.GetUtcNow();
        var (from, until) = string.IsNullOrWhiteSpace(since)
            ? ProjectManagers.DayBounds(ProjectManagers.DayOf(now, Zone), Zone)
            : (InstantOrRefuse(since), now.AddMinutes(1));

        var entries = (await store.ListAsync(named, from, until, cancellationToken).ConfigureAwait(false))
            .Where(entry => only is null || entry.Kind == only)
            .ToList();

        return new DigestPayload(
            named,
            from,
            until,
            [.. entries.Select(DigestEntryPayload.From)],
            ProjectManagers.LastMergeOrder(entries));
    }

    private IProjectManagerDigest Store() =>
        digest ?? throw Refused("digest.unavailable", "This host keeps no project manager digest.");

    private static string RepositoryOrRefuse(string? repository)
    {
        var trimmed = repository?.Trim() ?? string.Empty;
        var parts = trimmed.Split('/');

        return parts.Length == 2 && parts.All(part => part.Length > 0 && !part.Any(char.IsWhiteSpace))
            ? trimmed
            : throw Refused("digest.repository", $"repository must be owner/name, not '{repository}'.");
    }

    private static string TextOrRefuse(string? text, string name)
    {
        var trimmed = text?.Trim() ?? string.Empty;

        if (trimmed.Length == 0) throw Refused("digest.text", $"{name} is required.");
        if (trimmed.Length > MaxText) throw Refused("digest.text", $"{name} is at most {MaxText} characters.");

        return trimmed;
    }

    private static DateTimeOffset InstantOrRefuse(string since) =>
        DateTimeOffset.TryParse(since.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at
            : throw Refused("digest.since", $"since must be an ISO 8601 instant, not '{since}'.");

    private static Exception Refused(string code, string message) => McpFailure.From(Error.Validation(code, message));
}

/// <summary>What <c>list_digest</c> answered.</summary>
/// <param name="Repository">The repository it was narrowed to, or null for every one.</param>
/// <param name="From">The first instant read.</param>
/// <param name="Until">The instant read up to, not included.</param>
/// <param name="Entries">The lines, oldest first.</param>
/// <param name="MergeOrder">The merge order the newest verdict listed carried, or null.</param>
public sealed record DigestPayload(
    string? Repository,
    DateTimeOffset From,
    DateTimeOffset Until,
    IReadOnlyList<DigestEntryPayload> Entries,
    IReadOnlyList<int>? MergeOrder);

/// <summary>One digest line on the wire.</summary>
/// <param name="Id">The line's id.</param>
/// <param name="Repository">The project manager's repository.</param>
/// <param name="Kind">Its kind, as <see cref="ProjectManagers.WireName"/> spells it.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Subject">What it was about.</param>
/// <param name="Decision">What it did.</param>
/// <param name="Note">What settled it, or null.</param>
/// <param name="PullRequest">A verdict's pull request, else null.</param>
/// <param name="Head">A verdict's head commit, else null.</param>
/// <param name="MergeOrder">A verdict's merge order, else null.</param>
public sealed record DigestEntryPayload(
    Guid Id,
    string Repository,
    string Kind,
    DateTimeOffset At,
    string Subject,
    string Decision,
    string? Note,
    int? PullRequest,
    string? Head,
    IReadOnlyList<int>? MergeOrder)
{
    /// <summary><paramref name="entry"/> on the wire.</summary>
    public static DigestEntryPayload From(ProjectManagerDigestEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new DigestEntryPayload(
            entry.Id,
            entry.Repository,
            ProjectManagers.WireName(entry.Kind),
            entry.At,
            entry.Subject,
            entry.Decision,
            entry.Note,
            entry.PullRequest,
            entry.Head,
            entry.MergeOrder);
    }
}
