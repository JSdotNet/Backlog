using Backlog.Modules.Factory.Work;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.UnitTests.Work;

/// <summary>
/// A run moves its Backlog entry through Work's published surface, as the <c>transition</c> tool
/// does (local ADR 0094 §22): the task moves itself, so a move the lifecycle refuses comes back as
/// the task's own words, a status the entry already holds writes nothing, and a host with no Tasks
/// says so rather than throwing.
/// </summary>
public sealed class WorkEntryStatusTests
{
    private static readonly Guid EntryId = Guid.Parse("58cc75e8-1894-4640-975a-4b2c24ef2f39");

    [Fact]
    public async Task A_move_sends_the_entry_to_the_status_and_answers_nothing()
    {
        var tasks = new Tasks(EntryStatus.Ready);

        var refusal = await WorkEntryStatus.MoveAsync(tasks, tasks, EntryId, "in-progress", TestContext.Current.CancellationToken);

        Assert.Null(refusal);
        Assert.Equal([new ChangeTaskStatus.Command(EntryId, EntryStatus.InProgress)], tasks.Moves);
    }

    [Fact]
    public async Task A_status_the_entry_already_holds_writes_nothing()
    {
        var tasks = new Tasks(EntryStatus.InProgress);

        var refusal = await WorkEntryStatus.MoveAsync(tasks, tasks, EntryId, "in-progress", TestContext.Current.CancellationToken);

        Assert.Null(refusal);
        Assert.Empty(tasks.Moves);
    }

    [Fact]
    public async Task A_move_the_task_refuses_answers_the_tasks_own_words()
    {
        var tasks = new Tasks(EntryStatus.Done) { Refuses = "A done entry does not go back to draft." };

        var refusal = await WorkEntryStatus.MoveAsync(tasks, tasks, EntryId, "draft", TestContext.Current.CancellationToken);

        Assert.Equal("A done entry does not go back to draft.", refusal);
    }

    [Theory]
    [InlineData("blocked", "'blocked' is not a status.")]
    [InlineData("", "'' is not a status.")]
    public async Task A_word_that_is_no_status_is_refused_before_the_entry_is_read(string status, string expected)
    {
        var tasks = new Tasks(EntryStatus.Ready);

        var refusal = await WorkEntryStatus.MoveAsync(tasks, tasks, EntryId, status, TestContext.Current.CancellationToken);

        Assert.Equal(expected, refusal);
        Assert.Equal(0, tasks.Reads);
        Assert.Empty(tasks.Moves);
    }

    [Fact]
    public async Task An_entry_the_backlog_does_not_hold_is_named()
    {
        var tasks = new Tasks(status: null);

        var refusal = await WorkEntryStatus.MoveAsync(tasks, tasks, EntryId, "done", TestContext.Current.CancellationToken);

        Assert.Equal($"No entry {EntryId:D}.", refusal);
        Assert.Empty(tasks.Moves);
    }

    /// <summary>Each move resolves Work's handlers in a scope of its own, since Work's entries are
    /// scoped to a window; a host that composed no Tasks is told, and nothing throws.</summary>
    [Fact]
    public async Task The_mover_resolves_works_handlers_in_a_scope_or_says_the_host_has_none()
    {
        var tasks = new Tasks(EntryStatus.Ready);
        using var composed = new ServiceCollection()
            .AddScoped<IQueryHandler<GetTask.Query, TaskView?>>(_ => tasks)
            .AddScoped<ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>>(_ => tasks)
            .BuildServiceProvider();
        using var bare = new ServiceCollection().BuildServiceProvider();
        var cancellationToken = TestContext.Current.CancellationToken;

        var moved = await new WorkEntryStatus(composed.GetRequiredService<IServiceScopeFactory>()).MoveAsync(EntryId, "done", cancellationToken);
        var none = await new WorkEntryStatus(bare.GetRequiredService<IServiceScopeFactory>()).MoveAsync(EntryId, "done", cancellationToken);

        Assert.Null(moved);
        Assert.Equal([new ChangeTaskStatus.Command(EntryId, EntryStatus.Done)], tasks.Moves);
        Assert.Equal("This host composed no Tasks.", none);
    }

    /// <summary>The one entry, at <paramref name="status"/>, or none when it is null.</summary>
    private sealed class Tasks(EntryStatus? status) :
        IQueryHandler<GetTask.Query, TaskView?>,
        ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>
    {
        public string? Refuses { get; init; }

        public int Reads { get; private set; }

        public List<ChangeTaskStatus.Command> Moves { get; } = [];

        public Task<TaskView?> Handle(GetTask.Query query, CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(status is { } held && query.Id == EntryId ? Entry(held) : null);
        }

        public Task<Result<ChangeTaskStatus.Response>> Handle(ChangeTaskStatus.Command command, CancellationToken cancellationToken = default)
        {
            if (Refuses is { } refusal)
                return Task.FromResult(Result.Failure<ChangeTaskStatus.Response>(new Error("work.task.status-lifecycle", refusal)));

            Moves.Add(command);
            return Task.FromResult(Result.Success(new ChangeTaskStatus.Response(Entry(command.To))));
        }

        private static TaskView Entry(EntryStatus held) =>
            new(EntryId, "Fold Factory", string.Empty, EntryType.Task, Priority.Medium, held, null, [], 0, 0, 0, Array.Empty<EntryProjectionDto>());
    }
}
