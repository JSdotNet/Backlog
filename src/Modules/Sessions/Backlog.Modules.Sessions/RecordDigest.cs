using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.DigestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>record_digest</c>: a project manager records one step of its tick in its repository's
/// digest (local ADR 0094 §16 step 9) — what a tick did that no Backlog call carries. Answers and
/// gate decisions are never written here; the app reads them from the calls that gave them.
/// </summary>
public static class RecordDigest
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Repository,
        string Kind,
        string Subject,
        string Decision,
        string? Note = null,
        int? PullRequest = null,
        string? Head = null,
        IReadOnlyList<int>? MergeOrder = null,
        string? SessionId = null);

    /// <summary>Checks the step against its kind and appends it to the digest.</summary>
    /// <param name="digest">The digest; null where the host composed none, and then the tool refuses.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    public sealed class Handler(IProjectManagerDigest? digest = null, TimeProvider? clock = null) : ICommandHandler<Command, DigestEntryPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<DigestEntryPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (repository, kind, subject, decision, note, pullRequest, head, mergeOrder, _) = command;

            var store = Store(digest);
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
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DigestEntryPayload> handler)
    {
        public const string Name = "record_digest";

        [McpServerTool(Name = Name, Title = "Record a project manager's step in its digest", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "A project manager records one step of its tick in its repository's digest, the one its loop card shows the "
            + "person: kind 'steer' (a message sent to a stuck session's terminal), 'verdict' (a review verdict for a pull "
            + "request's head commit, with pullRequest, head and the mergeOrder then), 'gate-to-person' (a gate it passed to "
            + "the person, and why) or 'follow-up' (a blocked run followed up with a proposal). An answer and a gate it "
            + "approved are recorded from the answer_question and decide_gate call itself, never here. Calling it twice "
            + "records two lines.")]
        public Task<DigestEntryPayload> RecordDigestAsync(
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
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, kind, subject, decision, note, pullRequest, head, mergeOrder, sessionId), cancellationToken);
    }
}
