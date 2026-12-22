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
using Backlog.Tests;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// The dispatcher tools of local ADR 0094 §4 over the queue: a claim takes the 2-minute
/// lease or reports the request taken, a mark moves a claimed request to Started or
/// back to Requested, and the list answers the queue for a dispatcher that restarts —
/// each answer carrying the brief the server built.
/// </summary>
public class SessionRequestToolsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly InMemorySessionRequestStore _queue;
    private readonly SessionRequestToolsUnderTest _tools;

    public SessionRequestToolsTests()
    {
        _queue = new InMemorySessionRequestStore(_clock);
        _tools = new SessionRequestToolsUnderTest(_queue, _clock);
    }

    private SessionRequest Entry(Guid? entryId = null) =>
        _queue.Add(SessionRequests.ForEntry(entryId ?? Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", _clock.GetUtcNow()));

    private SessionRequest Plan(string tag) =>
        _queue.Add(SessionRequests.ForPlan(tag, "JSdotNet/Backlog", @"D:\Repos\Backlog", _clock.GetUtcNow()));

    [Fact]
    public async Task A_claim_takes_the_request_under_a_two_minute_lease_and_carries_the_brief()
    {
        var entryId = Guid.Parse("cec5cf9f-a7c2-4d55-b487-eb1a2f9ded45");
        var request = Entry(entryId);

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, " manager-1 ", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(answer.Claimed);
        Assert.Null(answer.Refusal);
        Assert.Equal("claimed", answer.Request.State);
        Assert.Equal("manager-1", answer.Request.ClaimedBy);
        Assert.Equal(Noon + TimeSpan.FromMinutes(2), answer.Request.LeaseEndsAt);
        Assert.Equal("entry", answer.Request.Kind);
        Assert.Equal(@"D:\Repos\Backlog", answer.Request.CloneFolder);
        Assert.Equal("/backlog-tools:run-plan-item entry `cec5cf9f-a7c2-4d55-b487-eb1a2f9ded45`:", answer.Request.Brief);
    }

    [Fact]
    public async Task A_claim_on_a_request_another_dispatcher_holds_reports_it_taken()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-2", cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(answer.Claimed);
        Assert.Contains("Claimed", answer.Refusal, StringComparison.Ordinal);
        Assert.Equal("manager-1", answer.Request.ClaimedBy);
    }

    [Fact]
    public async Task Two_dispatchers_claim_the_same_request()
    {
        // Given a request is Requested and two dispatchers received it
        var request = Entry();
        var first = await _tools.ListSessionRequests.ListSessionRequestsAsync("requested", TestContext.Current.CancellationToken);
        var second = await _tools.ListSessionRequests.ListSessionRequestsAsync("requested", TestContext.Current.CancellationToken);
        Assert.Equal(request.Id, Assert.Single(first.Requests).Id);
        Assert.Equal(request.Id, Assert.Single(second.Requests).Id);

        // When both claim it
        var firstClaim = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);
        var secondClaim = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-2", cancellationToken: TestContext.Current.CancellationToken);

        // Then the first claim holds it and the second is refused
        Assert.True(firstClaim.Claimed);
        Assert.False(secondClaim.Claimed);
        Assert.NotNull(secondClaim.Refusal);
        Assert.Equal("manager-1", (await _queue.GetAsync(request.Id, TestContext.Current.CancellationToken))!.ClaimedBy);
    }

    /// <summary>A dispatcher whose first answer was lost and that claims again already
    /// holds the request, and is told so rather than told it was taken.</summary>
    [Fact]
    public async Task A_repeated_claim_by_the_holder_reports_it_held_without_renewing_the_lease()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromSeconds(30));

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(answer.Claimed);
        Assert.Null(answer.Refusal);
        Assert.Equal(Noon + TimeSpan.FromMinutes(2), answer.Request.LeaseEndsAt);
    }

    [Fact]
    public async Task A_claim_whose_lease_ran_out_can_be_taken_by_another_dispatcher()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        _clock.Advance(TimeSpan.FromMinutes(2));

        var listed = await _tools.ListSessionRequests.ListSessionRequestsAsync("requested", TestContext.Current.CancellationToken);
        Assert.Equal(request.Id, Assert.Single(listed.Requests).Id);

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-2", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(answer.Claimed);
        Assert.Equal("manager-2", answer.Request.ClaimedBy);
    }

    [Fact]
    public async Task A_claim_on_an_unknown_request_is_refused_naming_it()
    {
        var id = Guid.NewGuid();

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            _tools.ClaimSessionRequest.ClaimSessionRequestAsync(id, "manager-1", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains(id.ToString("D"), failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_claim_without_a_dispatcher_is_refused()
    {
        var request = Entry();

        await Assert.ThrowsAsync<McpException>(() =>
            _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "  ", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(SessionRequestState.Requested, (await _queue.GetAsync(request.Id, TestContext.Current.CancellationToken))!.State);
    }

    [Fact]
    public async Task Marking_started_records_the_session_and_ends_the_lease()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "Started", "manager-1", "session-a", TestContext.Current.CancellationToken);

        Assert.Equal("started", answer.Outcome);
        Assert.True(answer.Marked);
        Assert.Equal("started", answer.Request.State);
        Assert.Equal("session-a", answer.Request.SessionId);
        Assert.Null(answer.Request.LeaseEndsAt);
    }

    /// <summary>The transcript id is the key: a dispatcher that reports the Claude desktop
    /// app's id has the request stored under the transcript id the desktop record names,
    /// and an id no record names yet is kept as reported.</summary>
    [Theory]
    [InlineData("local_1", "cli-1")]
    [InlineData("cli-1", "cli-1")]
    [InlineData("local_new", "local_new")]
    public async Task Marking_started_stores_the_transcript_id_a_desktop_alias_resolves_to(string reported, string stored)
    {
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, sessions: new StubSessionSource(StubSessionSource.Claude("cli-1", "local_1")));
        var request = Entry();
        await tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "started", "manager-1", reported, TestContext.Current.CancellationToken);

        Assert.True(answer.Marked);
        Assert.Equal(stored, answer.Request.SessionId);
    }

    [Fact]
    public async Task Marking_started_after_the_lease_ran_out_still_records_the_session_while_nobody_else_claimed()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMinutes(3));

        var answer = await _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "started", "manager-1", "session-a", TestContext.Current.CancellationToken);

        Assert.True(answer.Marked);
        Assert.Null(answer.Refusal);
        Assert.Equal("started", answer.Request.State);
        Assert.Equal("session-a", answer.Request.SessionId);
    }

    [Fact]
    public async Task Marking_started_without_a_session_id_is_refused_and_moves_nothing()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<McpException>(() =>
            _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "started", "manager-1", null, TestContext.Current.CancellationToken));

        Assert.Equal(SessionRequestState.Claimed, (await _queue.GetAsync(request.Id, TestContext.Current.CancellationToken))!.State);
    }

    [Fact]
    public async Task Marking_released_puts_the_request_back_to_requested()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "released", "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(answer.Marked);
        Assert.Equal("requested", answer.Request.State);
        Assert.Null(answer.Request.ClaimedBy);
        Assert.Equal(request.Id, (await _queue.NextAsync(TestContext.Current.CancellationToken))!.Id);
    }

    [Fact]
    public async Task A_dispatcher_that_does_not_hold_the_claim_cannot_mark_it()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "started", "manager-2", "session-b", TestContext.Current.CancellationToken);

        Assert.False(answer.Marked);
        Assert.Equal("Another dispatcher holds the claim.", answer.Refusal);
        Assert.Equal("claimed", answer.Request.State);
    }

    [Fact]
    public async Task An_outcome_other_than_started_or_released_is_refused()
    {
        var request = Entry();

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            _tools.MarkSessionRequest.MarkSessionRequestAsync(request.Id, "linked", "manager-1", "session-a", TestContext.Current.CancellationToken));

        Assert.Contains("'started' or 'released'", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_list_answers_every_request_oldest_first_with_its_brief()
    {
        var first = Entry();
        _clock.Advance(TimeSpan.FromSeconds(1));
        var second = Plan("+session-dispatch");

        var answer = await _tools.ListSessionRequests.ListSessionRequestsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(answer.State);
        Assert.Equal(2, answer.Count);
        Assert.Equal([first.Id, second.Id], answer.Requests.Select(request => request.Id));

        var plan = answer.Requests[1];
        Assert.Equal("plan", plan.Kind);
        Assert.Equal("session-dispatch", plan.PlanTag);
        Assert.Null(plan.EntryId);
        Assert.Equal("/backlog-desktop:execute-plan +session-dispatch branch", plan.Brief);
    }

    [Fact]
    public async Task The_requested_list_follows_the_order_the_person_set()
    {
        var older = Entry();
        _clock.Advance(TimeSpan.FromSeconds(1));
        var plan = Plan("+session-dispatch");
        _clock.Advance(TimeSpan.FromSeconds(1));
        var newer = Entry();
        await _queue.MoveAsync(plan.Id, 0, TestContext.Current.CancellationToken);
        await _queue.MoveAsync(newer.Id, 1, TestContext.Current.CancellationToken);

        var answer = await _tools.ListSessionRequests.ListSessionRequestsAsync("requested", TestContext.Current.CancellationToken);

        Assert.Equal([plan.Id, newer.Id, older.Id], answer.Requests.Select(request => request.Id));
    }

    [Fact]
    public void No_tool_moves_a_request_in_the_queue()
    {
        // Every tool the Sessions set lists, read off each use case's Tool.
        var names = SessionsMcpTools.Tools.Groups
            .SelectMany(group => group.ToolType.GetMethods())
            .SelectMany(method => method.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), inherit: false))
            .Cast<ModelContextProtocol.Server.McpServerToolAttribute>()
            .Select(tool => tool.Name ?? string.Empty)
            .ToList();

        Assert.NotEmpty(names);
        Assert.DoesNotContain(names, name =>
            name.Contains("move", StringComparison.OrdinalIgnoreCase)
            || name.Contains("order", StringComparison.OrdinalIgnoreCase)
            || name.Contains("rank", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_list_narrows_to_one_state()
    {
        var waiting = Entry();
        var claimed = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(claimed.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        var answer = await _tools.ListSessionRequests.ListSessionRequestsAsync("Claimed", TestContext.Current.CancellationToken);

        Assert.Equal("claimed", answer.State);
        Assert.Equal(claimed.Id, Assert.Single(answer.Requests).Id);
        Assert.DoesNotContain(answer.Requests, request => request.Id == waiting.Id);
    }

    // --- a paused queue ---------------------------------------------------------

    [Fact]
    public async Task A_claim_on_a_paused_queue_is_refused_naming_the_pause_and_leaves_the_request_Requested()
    {
        var request = Entry();
        await _queue.SetPausedAsync(true, TestContext.Current.CancellationToken);

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(answer.Claimed);
        Assert.Equal("The session queue is paused.", answer.Refusal);
        Assert.Equal("requested", answer.Request.State);
        Assert.Null(answer.Request.ClaimedBy);
    }

    [Fact]
    public async Task The_holder_reclaiming_on_a_paused_queue_still_holds_its_claim()
    {
        var request = Entry();
        await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);
        await _queue.SetPausedAsync(true, TestContext.Current.CancellationToken);

        var answer = await _tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "manager-1", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(answer.Claimed);
        Assert.Null(answer.Refusal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_list_says_whether_the_queue_is_paused(bool paused)
    {
        Entry();
        await _queue.SetPausedAsync(paused, TestContext.Current.CancellationToken);

        var answer = await _tools.ListSessionRequests.ListSessionRequestsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(paused, answer.Paused);
        Assert.Equal(1, answer.Count);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("1")]
    [InlineData("+1")]
    [InlineData("claimed,started")]
    public async Task The_list_refuses_a_state_it_does_not_know(string state)
    {
        await Assert.ThrowsAsync<McpException>(() =>
            _tools.ListSessionRequests.ListSessionRequestsAsync(state, TestContext.Current.CancellationToken));
    }
}
