using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using ModelContextProtocol;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Goals.Mcp;

/// <summary>
/// The impediment tools (<c>.devbook/domain/work/features.goals.md#impediments-for-agents</c>):
/// <c>raise_impediment</c>, <c>set_impediment_state</c>, <c>link_to_impediment</c> and
/// <c>unlink_from_impediment</c>. Each hands its arguments to its use
/// case, which sends Work's published impediment command, answers the impediment with its state as a wire token,
/// and turns a refusal into the failure a client sees.
/// </summary>
public sealed class ImpedimentToolsTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The tools over <paramref name="port"/>, with <c>acme/payments</c> the one
    /// registered repository.</summary>
    private static ImpedimentToolCalls Tools(FakeImpediments port) =>
        new(port, new FakeRepositoryDirectory([new TasksRepositoryRef("payments", "Acme", "Payments")]));

    /// <summary>Each impediment tool as the server builds it: its use case's handler over
    /// <paramref name="port"/>, called with the tool's own arguments.</summary>
    private sealed class ImpedimentToolCalls(FakeImpediments port, IRepositoryDirectory repositories)
    {
        public Task<ImpedimentPayload> RaiseAsync(
            string title,
            Guid[]? holdsBack = null,
            ImpedimentPullRequestArgument[]? pullRequests = null,
            string[]? planTags = null,
            string? note = null,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new RaiseImpedimentForAgent.Tool(new RaiseImpedimentForAgent.Handler(repositories, port))
                .RaiseAsync(title, holdsBack, pullRequests, planTags, note, sessionId, cancellationToken);

        public Task<ImpedimentPayload> SetStateAsync(Guid id, string state, string? with = null, string? sessionId = null, CancellationToken cancellationToken = default) =>
            new SetImpedimentState.Tool(new SetImpedimentState.Handler(port)).SetStateAsync(id, state, with, sessionId, cancellationToken);

        public Task<ImpedimentPayload> LinkAsync(
            Guid id,
            string? planTag = null,
            Guid? taskId = null,
            string? repository = null,
            int? number = null,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new LinkToImpediment.Tool(new LinkToImpediment.Handler(repositories, port)).LinkAsync(id, planTag, taskId, repository, number, sessionId, cancellationToken);

        public Task<ImpedimentPayload> UnlinkAsync(
            Guid id,
            string? planTag = null,
            Guid? taskId = null,
            string? repository = null,
            int? number = null,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new UnlinkFromImpediment.Tool(new UnlinkFromImpediment.Handler(repositories, port)).UnlinkAsync(id, planTag, taskId, repository, number, sessionId, cancellationToken);
    }

    [Fact]
    public async Task Raise_hands_title_tasks_and_note_to_the_port_and_answers_the_impediment()
    {
        var port = new FakeImpediments();
        var task = Guid.NewGuid();

        var payload = await Tools(port).RaiseAsync("Bank sample files missing", [task], note: "Asked twice", cancellationToken: Cancellation);

        Assert.Equal("Bank sample files missing", port.Raised!.Title);
        Assert.Equal("Asked twice", port.Raised.Note);
        Assert.Equal([HeldBackItemDto.ForTask(task)], port.Raised.HoldsBack);
        Assert.Equal("new", payload.State);
        Assert.Equal("Bank sample files missing", payload.Title);
        Assert.Equal([task], payload.HoldsBack);
        Assert.Empty(payload.PullRequests);
        Assert.Empty(payload.Plans);
        Assert.Equal("new", Assert.Single(payload.History).State);
    }

    /// <summary>Scenario "An agent raises with all three kinds": the pull request's
    /// repository is resolved through the registry, so the registered <c>owner/name</c> is
    /// what is held back; the answer keeps <c>holdsBack</c> as task ids and adds the pull
    /// requests and plans beside them.</summary>
    [Fact]
    public async Task Raise_takes_tasks_pull_requests_and_plan_tags()
    {
        var port = new FakeImpediments();
        var task = Guid.NewGuid();

        var payload = await Tools(port).RaiseAsync(
            "Bank sandbox down",
            [task],
            [new ImpedimentPullRequestArgument("acme/payments", 412)],
            ["+bank-integration"],
            cancellationToken: Cancellation);

        Assert.Equal(
            [HeldBackItemDto.ForTask(task), HeldBackItemDto.ForPullRequest("Acme/Payments", 412), HeldBackItemDto.ForPlan("+bank-integration")],
            port.Raised!.HoldsBack);

        // The answer is the port's: its tasks, pull requests and plans, each in its own list.
        Assert.Equal([task], payload.HoldsBack);
        Assert.Equal([new ImpedimentPullRequestPayload("Acme/Payments", 412)], payload.PullRequests);
        Assert.Equal(["+bank-integration"], payload.Plans);
    }

    [Fact]
    public async Task Raise_refuses_a_pull_request_in_a_repository_nobody_registered_before_the_port_is_asked()
    {
        var port = new FakeImpediments();

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(port).RaiseAsync(
            "Bank sandbox down",
            pullRequests: [new ImpedimentPullRequestArgument("acme/unknown", 7)],
            cancellationToken: Cancellation));

        Assert.StartsWith("repository.not_found", failure.Message, StringComparison.Ordinal);
        Assert.Null(port.Raised);
    }

    /// <summary>Scenarios "A pull request no task covers" and "A plan", through MCP: exactly
    /// one selector names the item, and the port links it.</summary>
    [Fact]
    public async Task Link_hands_the_one_item_its_selector_names_to_the_port()
    {
        var port = new FakeImpediments();
        var id = Guid.NewGuid();
        var task = Guid.NewGuid();
        var tools = Tools(port);

        await tools.LinkAsync(id, taskId: task, cancellationToken: Cancellation);
        await tools.LinkAsync(id, planTag: " +goals-standup ", cancellationToken: Cancellation);
        var payload = await tools.LinkAsync(id, repository: "ACME/payments", number: 412, cancellationToken: Cancellation);

        Assert.Equal(
            [
                (id, HeldBackItemDto.ForTask(task)),
                (id, HeldBackItemDto.ForPlan("+goals-standup")),
                (id, HeldBackItemDto.ForPullRequest("Acme/Payments", 412)),
            ],
            port.HeldBack);
        Assert.Equal([new ImpedimentPullRequestPayload("Acme/Payments", 412)], payload.PullRequests);
    }

    /// <summary>Scenario "A pull request without its repository is refused": nothing reaches
    /// the port, so the impediment is unchanged.</summary>
    [Theory]
    [InlineData(null, null, null, null, "selector.required")]
    [InlineData("goals", null, null, 412, "selector.required")]
    [InlineData(null, "00000000-0000-0000-0000-000000000001", "acme/payments", 412, "selector.required")]
    [InlineData(null, null, null, 412, "selector.incomplete")]
    [InlineData(null, null, "acme/payments", null, "selector.incomplete")]
    public async Task Link_and_unlink_take_exactly_one_whole_selector(string? planTag, string? taskId, string? repository, int? number, string code)
    {
        var port = new FakeImpediments();
        var tools = Tools(port);
        Guid? task = taskId is null ? null : Guid.Parse(taskId);

        var linked = await Assert.ThrowsAsync<McpException>(() => tools.LinkAsync(Guid.NewGuid(), planTag, task, repository, number, cancellationToken: Cancellation));
        var unlinked = await Assert.ThrowsAsync<McpException>(() => tools.UnlinkAsync(Guid.NewGuid(), planTag, task, repository, number, cancellationToken: Cancellation));

        Assert.StartsWith(code, linked.Message, StringComparison.Ordinal);
        Assert.StartsWith(code, unlinked.Message, StringComparison.Ordinal);
        Assert.Empty(port.HeldBack);
        Assert.Empty(port.Released);
    }

    /// <summary>An unlink of what the impediment does not hold back reaches the session as the
    /// rule's own refusal, not as the impediment a real unlink answers.</summary>
    [Fact]
    public async Task Unlinking_what_it_does_not_hold_back_answers_the_rule()
    {
        var port = new FakeImpediments
        {
            ItemAnswer = Error.Validation("work.impediment.release-of-nothing-changes-nothing", "The impediment does not hold that item back, so nothing changed."),
        };

        var unlinked = await Assert.ThrowsAsync<McpException>(() => Tools(port).UnlinkAsync(Guid.NewGuid(), planTag: "goals-standup", cancellationToken: Cancellation));

        Assert.StartsWith("work.impediment.release-of-nothing-changes-nothing", unlinked.Message, StringComparison.Ordinal);
    }

    /// <summary>Scenario "Unlinking": an unlink passes a repository the registry no longer
    /// knows on as given, so a pull request held back in it can still be let go.</summary>
    [Fact]
    public async Task Unlink_hands_the_item_to_the_port_even_in_a_repository_since_removed()
    {
        var port = new FakeImpediments();
        var id = Guid.NewGuid();
        var tools = Tools(port);

        await tools.UnlinkAsync(id, repository: "acme/payments", number: 412, cancellationToken: Cancellation);
        await tools.UnlinkAsync(id, repository: " acme/legacy-billing ", number: 77, cancellationToken: Cancellation);

        Assert.Equal(
            [(id, HeldBackItemDto.ForPullRequest("Acme/Payments", 412)), (id, HeldBackItemDto.ForPullRequest("acme/legacy-billing", 77))],
            port.Released);
    }

    [Fact]
    public async Task A_refused_link_reaches_the_client_with_its_code()
    {
        var port = new FakeImpediments { ItemAnswer = GoalsErrors.ImpedimentNotFound(Guid.Empty) };

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(port).LinkAsync(Guid.Empty, planTag: "goals", cancellationToken: Cancellation));

        Assert.StartsWith("work.impediment_not_found", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("reported", ImpedimentState.Reported, "reported")]
    [InlineData("Escalated", ImpedimentState.Escalated, "escalated")]
    [InlineData("being-handled", ImpedimentState.BeingHandled, "being-handled")]
    [InlineData(" resolved ", ImpedimentState.Resolved, "resolved")]
    public async Task Set_state_reads_the_wire_token_and_records_who(string token, ImpedimentState expected, string answered)
    {
        var port = new FakeImpediments();
        var id = Guid.NewGuid();

        var payload = await Tools(port).SetStateAsync(id, token, "bank support", cancellationToken: Cancellation);

        Assert.Equal((id, expected, "bank support"), port.Moved);
        Assert.Equal(answered, payload.State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("blocked")]
    [InlineData("being handled")]
    public async Task An_unknown_state_is_refused_before_the_port_is_asked(string token)
    {
        var port = new FakeImpediments();

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(port).SetStateAsync(Guid.NewGuid(), token, null, cancellationToken: Cancellation));

        Assert.StartsWith("work.impediment_state_unknown", failure.Message, StringComparison.Ordinal);
        Assert.Null(port.Moved);
    }

    [Fact]
    public async Task A_refused_move_reaches_the_client_with_its_code()
    {
        var port = new FakeImpediments
        {
            MoveAnswer = GoalsErrors.ImpedimentMoveNotAllowed(ImpedimentState.Escalated, ImpedimentState.Reported)
        };

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(port).SetStateAsync(Guid.NewGuid(), "reported", null, cancellationToken: Cancellation));

        Assert.StartsWith("work.impediment.moves-forward", failure.Message, StringComparison.Ordinal);
    }
}

/// <summary>Work's published impediment commands the tools send, recording what a tool asked of them.</summary>
internal sealed class FakeImpediments :
    ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>,
    ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>>,
    ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>>,
    ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>>
{
    public RaiseImpediment.Command? Raised { get; private set; }

    public (Guid Id, ImpedimentState State, string? With)? Moved { get; private set; }

    public Error? MoveAnswer { get; init; }

    /// <summary>The refusal a link or an unlink answers, or null to take it.</summary>
    public Error? ItemAnswer { get; init; }

    public List<(Guid Id, HeldBackItemDto Item)> HeldBack { get; } = [];

    public List<(Guid Id, HeldBackItemDto Item)> Released { get; } = [];

    private static ImpedimentDto Dto(Guid id, string title, ImpedimentState state, IReadOnlyList<HeldBackItemDto> holds) =>
        new(id, title, state, null, null, null, null, [new ImpedimentStateChangeDto(state, new DateOnly(2026, 10, 17), null)], holds);

    public Task<Result<RaiseImpediment.Response>> Handle(RaiseImpediment.Command command, CancellationToken cancellationToken = default)
    {
        Raised = command;
        return Task.FromResult(Result.Success(new RaiseImpediment.Response(Dto(Guid.NewGuid(), command.Title!, ImpedimentState.New, command.HoldsBack ?? []))));
    }

    public Task<Result<MoveImpediment.Response>> Handle(MoveImpediment.Command command, CancellationToken cancellationToken = default)
    {
        if (MoveAnswer is { } error) return Task.FromResult(Result.Failure<MoveImpediment.Response>(error));

        Moved = (command.ImpedimentId, command.State, command.With);
        return Task.FromResult(Result.Success(new MoveImpediment.Response(Dto(command.ImpedimentId, "Bank sample files missing", command.State, []))));
    }

    public Task<Result<HoldBackItem.Response>> Handle(HoldBackItem.Command command, CancellationToken cancellationToken = default)
    {
        if (ItemAnswer is { } error) return Task.FromResult(Result.Failure<HoldBackItem.Response>(error));

        HeldBack.Add((command.ImpedimentId, command.Item));
        return Task.FromResult(Result.Success(new HoldBackItem.Response(Dto(command.ImpedimentId, "Bank sample files missing", ImpedimentState.New, [command.Item]))));
    }

    public Task<Result<ReleaseItem.Response>> Handle(ReleaseItem.Command command, CancellationToken cancellationToken = default)
    {
        if (ItemAnswer is { } error) return Task.FromResult(Result.Failure<ReleaseItem.Response>(error));

        Released.Add((command.ImpedimentId, command.Item));
        return Task.FromResult(Result.Success(new ReleaseItem.Response(Dto(command.ImpedimentId, "Bank sample files missing", ImpedimentState.New, []))));
    }
}
