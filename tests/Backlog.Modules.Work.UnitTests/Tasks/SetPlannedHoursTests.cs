using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Features.SaveTaskFromText;
using Backlog.Modules.Work.Tasks.Features.SetPlannedHours;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// Setting the hours a person sets aside for a task on given days, as a use case.
/// <para>
/// The blocks are the task's own field, beside its text rather than in it, as the
/// Devbook references are: the text save neither writes nor clears them. A block is a
/// day and a number of hours; one a day.
/// </para>
/// </summary>
public sealed class SetPlannedHoursTests
{
    private static readonly DateOnly Monday = new(2026, 10, 12);

    [Fact]
    public async Task The_whole_list_is_written_in_date_order_and_answered()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);
        store.Writes = 0;

        var result = await Handle(store, entry.Id, [new(Monday.AddDays(2), 2m), new(Monday, 3m)]);

        var ok = Assert.IsType<Ok<TaskItemDto>>(result.Value);
        Assert.Equal([new PlannedHoursDto(Monday, 3m), new PlannedHoursDto(Monday.AddDays(2), 2m)], ok.Value.PlannedHours);
        Assert.Equal([Monday, Monday.AddDays(2)], store.Entries[entry.Id].PlannedHours.Select(block => block.On));
        Assert.Equal(1, store.Writes);
    }

    /// <summary>A day holds one block: the last figure given for a day is the one kept.</summary>
    [Fact]
    public async Task A_day_holds_one_block_and_the_last_figure_wins()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);

        var result = await Handle(store, entry.Id, [new(Monday, 3m), new(Monday, 5m)]);

        Assert.Equal([new PlannedHoursDto(Monday, 5m)], Assert.IsType<Ok<TaskItemDto>>(result.Value).Value.PlannedHours);
    }

    [Fact]
    public async Task A_figure_is_kept_in_quarters_of_an_hour()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);

        var result = await Handle(store, entry.Id, [new(Monday, 2.4m)]);

        Assert.Equal(2.5m, Assert.Single(Assert.IsType<Ok<TaskItemDto>>(result.Value).Value.PlannedHours).Hours);
    }

    [Fact]
    public async Task An_empty_list_clears_the_blocks()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        entry.SetPlannedHours([PlannedHoursBlock.Create(Monday, 3m)]);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);

        var result = await Handle(store, entry.Id, []);

        var ok = Assert.IsType<Ok<TaskItemDto>>(result.Value);
        Assert.Empty(ok.Value.PlannedHours);
        Assert.Empty(store.Entries[entry.Id].PlannedHours);
    }

    /// <summary>Zero, less, or more than a day is no number of hours to plan: the call is
    /// a validation failure and nothing is written, not even the good blocks beside it.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(24.5)]
    public async Task A_figure_out_of_range_is_refused_and_nothing_is_written(double hours)
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        entry.SetPlannedHours([PlannedHoursBlock.Create(Monday, 3m)]);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);
        store.Writes = 0;

        var result = await Handle(store, entry.Id, [new(Monday.AddDays(1), 2m), new(Monday.AddDays(2), (decimal)hours)]);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(SetPlannedHoursCommandHandler.InvalidHoursCode, error.Code);
        // One rule, one sentence: the save words its refusal as the editor's form does.
        Assert.Equal(Assert.IsType<Failure>(PlannedHoursRules.WithinADay.Enforce((decimal)hours).Value).Error.Message, error.Message);
        Assert.Equal(0, store.Writes);
        Assert.Equal([PlannedHoursBlock.Create(Monday, 3m)], store.Entries[entry.Id].PlannedHours);
    }

    [Fact]
    public async Task A_missing_task_is_not_found()
    {
        var result = await Handle(new InMemoryTaskRepository(), Guid.NewGuid(), [new(Monday, 3m)]);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ErrorType.NotFound, error.Type);
    }

    /// <summary>The blocks are not in the text, so a save of the text leaves them where
    /// they are — and writes nothing about them into it.</summary>
    [Fact]
    public async Task Saving_the_text_leaves_the_blocks_alone_and_out_of_the_text()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);
        await Handle(store, entry.Id, [new(Monday, 3m)]);

        var saved = await new SaveTaskFromTextCommandHandler(store, new FakeRepositoryDirectory()).Handle(
            new SaveTaskFromTextCommand(entry.Id, "# Refactor sync, renamed\n`task` `!ready`\n\nA new body.\n", 0),
            TestContext.Current.CancellationToken);

        var savedOk = Assert.IsType<Ok<SavedTaskDto>>(saved.Value);
        Assert.Equal([new PlannedHoursDto(Monday, 3m)], savedOk.Value.Entry.PlannedHours);
        Assert.Equal([PlannedHoursBlock.Create(Monday, 3m)], store.Entries[entry.Id].PlannedHours);
        Assert.DoesNotContain("3h", store.Entries[entry.Id].ContentMd, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-10-12", store.Entries[entry.Id].ContentMd, StringComparison.Ordinal);
    }

    /// <summary>
    /// Through the handler pipeline a figure out of a day is refused by the rule's own id, and an
    /// empty list — a clear — passes validation to the handler (local ADR 0085 §12).
    /// </summary>
    [Fact]
    public async Task Through_the_pipeline_a_figure_out_of_a_day_is_refused_by_its_rule_and_a_clear_passes()
    {
        var store = new InMemoryTaskRepository();
        await using var services = new ServiceCollection()
            .AddTasksModule()
            .AddSingleton<ITaskRepository>(store)
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<SetPlannedHoursCommand, Result<TaskItemDto>>>();

        var refused = await handler.Handle(new SetPlannedHoursCommand(Guid.NewGuid(), [new(Monday, 0m)]), TestContext.Current.CancellationToken);
        var cleared = await handler.Handle(new SetPlannedHoursCommand(Guid.NewGuid(), []), TestContext.Current.CancellationToken);

        Assert.Equal(PlannedHoursRules.WithinADay.Id, Assert.IsType<Failure>(refused.Value).Error.Code);
        Assert.Equal(SetPlannedHoursCommandHandler.NotFound, Assert.IsType<Failure>(cleared.Value).Error);
    }

    private static Task<Result<TaskItemDto>> Handle(
        InMemoryTaskRepository store,
        Guid id,
        IReadOnlyList<PlannedHoursDto> blocks) =>
        new SetPlannedHoursCommandHandler(store)
            .Handle(new SetPlannedHoursCommand(id, blocks), TestContext.Current.CancellationToken);
}
