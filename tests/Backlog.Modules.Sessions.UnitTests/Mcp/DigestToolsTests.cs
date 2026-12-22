using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// <c>record_digest</c> and <c>list_digest</c> (local ADR 0094 §16 step 9): a project manager
/// records a steer, a verdict with its pull request, head and merge order, a gate passed to the
/// person and a follow-up — never an answer or a gate decision, which only their own call records
/// — and reads the person's local day back; the orchestrator reads the last merge order.
/// </summary>
public sealed class DigestToolsTests
{
    private const string Mine = "JSdotNet/Backlog";

    // 23:30 UTC on the 14th: in a zone two hours ahead it is already the 15th.
    private static readonly DateTimeOffset LateEvening = new(2026, 12, 14, 23, 30, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo TwoAhead = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    private readonly FakeTimeProvider _clock = new(LateEvening);
    private readonly ListedDigest _digest = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DigestToolsUnderTest Tools(TimeZoneInfo? zone = null) => new(_digest, _clock) { Zone = zone ?? TimeZoneInfo.Utc };

    [Fact]
    public async Task Each_kind_the_tick_records_is_kept_with_what_settled_it()
    {
        var tools = Tools();

        await tools.RecordDigest.RecordDigestAsync(Mine, "steer", "session-1", "The plan says SQLite.", "plan entry 4", cancellationToken: Ct);
        await tools.RecordDigest.RecordDigestAsync(Mine, "gate-to-person", "run-1:pv", "a protected path is touched", cancellationToken: Ct);
        await tools.RecordDigest.RecordDigestAsync(Mine, "follow-up", "run-2", "Split it in two", cancellationToken: Ct);
        var verdict = await tools.RecordDigest.RecordDigestAsync(Mine, "verdict", "#12@abc1234", "ready", "fits entry 4", pullRequest: 12, head: "abc1234", mergeOrder: [12, 9], cancellationToken: Ct);

        Assert.Equal("verdict", verdict.Kind);
        Assert.Equal(
            [ProjectManagerDigestKind.Steer, ProjectManagerDigestKind.GatePassed, ProjectManagerDigestKind.FollowUp, ProjectManagerDigestKind.Verdict],
            _digest.Entries.Select(entry => entry.Kind));
        Assert.Equal("plan entry 4", _digest.Entries[0].Note);
        Assert.Equal(12, _digest.Entries[3].PullRequest);
        Assert.Equal([12, 9], _digest.Entries[3].MergeOrder!);
    }

    /// <summary>An answer and a gate decision are the app's to record from their own call: a
    /// project manager cannot write one that no call made.</summary>
    [Theory]
    [InlineData("answer")]
    [InlineData("gate-decision")]
    [InlineData("queue")]
    public async Task An_answer_a_gate_decision_or_an_unknown_kind_is_refused(string kind)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => Tools().RecordDigest.RecordDigestAsync(Mine, kind, "q", "a", cancellationToken: Ct));

        Assert.Contains("digest.kind", refused.Message, StringComparison.Ordinal);
        Assert.Empty(_digest.Entries);
    }

    [Fact]
    public async Task A_verdict_names_its_pull_request_and_head_and_no_other_kind_does()
    {
        var tools = Tools();

        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync(Mine, "verdict", "#12", "ready", head: "abc", cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync(Mine, "verdict", "#12", "ready", pullRequest: 12, cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync(Mine, "steer", "s-1", "Nudge", pullRequest: 12, cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync("not a repository", "steer", "s-1", "Nudge", cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync(Mine, "steer", "s-1", "  ", cancellationToken: Ct));

        Assert.Empty(_digest.Entries);
    }

    /// <summary>Today is the person's local day: at 23:30 UTC, two hours ahead, a line written now
    /// is today's, and one written at noon UTC was yesterday's.</summary>
    [Fact]
    public async Task Today_is_read_in_local_time()
    {
        await _digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), Mine, ProjectManagerDigestKind.Steer, LateEvening.AddHours(-11.5), "s-0", "Earlier", null), Ct);
        await Tools(TwoAhead).RecordDigest.RecordDigestAsync(Mine, "steer", "s-1", "Now", cancellationToken: Ct);

        var local = await Tools(TwoAhead).ListDigest.ListDigestAsync(Mine, cancellationToken: Ct);
        var utc = await Tools().ListDigest.ListDigestAsync(Mine, cancellationToken: Ct);

        Assert.Equal(["s-1"], local.Entries.Select(entry => entry.Subject));
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 22, 0, 0, TimeSpan.Zero), local.From);
        Assert.Equal(["s-0", "s-1"], utc.Entries.Select(entry => entry.Subject));
    }

    /// <summary>The orchestrator's mend reads the merge order the newest verdict carried.</summary>
    [Fact]
    public async Task The_last_merge_order_is_the_newest_verdicts()
    {
        var tools = Tools();

        await tools.RecordDigest.RecordDigestAsync(Mine, "verdict", "#3@a", "hold", pullRequest: 3, head: "a", mergeOrder: [3, 4], cancellationToken: Ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await tools.RecordDigest.RecordDigestAsync(Mine, "verdict", "#4@b", "ready", pullRequest: 4, head: "b", mergeOrder: [4, 3], cancellationToken: Ct);
        await tools.RecordDigest.RecordDigestAsync(Mine, "steer", "s-1", "Nudge", cancellationToken: Ct);

        var read = await tools.ListDigest.ListDigestAsync(Mine, "verdict", LateEvening.AddDays(-7).ToString("O"), Ct);

        Assert.Equal(2, read.Entries.Count);
        Assert.Equal([4, 3], read.MergeOrder!);
        Assert.Null((await tools.ListDigest.ListDigestAsync("JSdotNet/Other", cancellationToken: Ct)).MergeOrder);
    }

    [Fact]
    public async Task A_host_with_no_digest_refuses_both()
    {
        var tools = new DigestToolsUnderTest(null, _clock);

        await Assert.ThrowsAsync<McpException>(() => tools.RecordDigest.RecordDigestAsync(Mine, "steer", "s", "n", cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.ListDigest.ListDigestAsync(Mine, cancellationToken: Ct));
    }

    /// <summary>A digest held in memory, read by instant and repository.</summary>
    private sealed class ListedDigest : IProjectManagerDigest
    {
        public List<ProjectManagerDigestEntry> Entries { get; } = [];

        public Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProjectManagerDigestEntry>>(
            [
                .. Entries
                    .Where(entry => entry.At >= from && entry.At < until
                        && (repository is null || string.Equals(entry.Repository, repository, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(entry => entry.At),
            ]);
    }
}
