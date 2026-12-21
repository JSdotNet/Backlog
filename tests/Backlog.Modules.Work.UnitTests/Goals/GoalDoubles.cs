using System.Text.Json;

using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>The goals kept in memory, as the SQLite row would keep them: saved whole over the
/// version they were loaded at, and handed back as stored — without the events they raised, at
/// the next version — in the person's order (<see cref="GoalOrder"/>). A goal saved without the
/// moment it was set is keyed by when it was first saved, as the SQLite store keys it by its
/// row's stamp.</summary>
internal sealed class InMemoryGoalRepository : IGoalRepository
{
    private readonly List<Goal> _all = [];

    public int Saves { get; private set; }

    public int Deletes { get; private set; }

    public Task<IReadOnlyList<Goal>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Goal>>(
        [
            .. _all
                .Select((goal, saved) => (Goal: goal, Key: GoalOrder.Key(goal.Rank, goal.CreatedAt ?? FirstSaved.AddTicks(saved))))
                .OrderBy(entry => entry.Key)
                .ThenBy(entry => entry.Goal.Id)
                .Select(entry => entry.Goal)
        ]);

    /// <summary>The stand-in for the stamp of a goal saved without a date: after every goal
    /// the tests set with one.</summary>
    private static readonly DateTimeOffset FirstSaved = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public Task<Goal?> GetAsync(GoalId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_all.FirstOrDefault(goal => goal.Id == id));

    public Task<bool> SaveAsync(Goal goal, uint expectedVersion, CancellationToken cancellationToken = default)
    {
        var index = _all.FindIndex(existing => existing.Id == goal.Id);
        var stored = index < 0 ? 0 : _all[index].Version;
        // As the SQLite store: a goal not stored yet is written whatever version was expected.
        if (index >= 0 && stored != expectedVersion) return Task.FromResult(false);

        Saves++;
        var kept = Goal.Restore(goal.Id, goal.Title, goal.Outcome, goal.DueDate, goal.Attachments, goal.CreatedAt, goal.Rank, index < 0 ? 0 : stored + 1);
        if (index < 0) _all.Add(kept);
        else _all[index] = kept;
        return Task.FromResult(true);
    }

    public Task DeleteAsync(GoalId id, CancellationToken cancellationToken = default)
    {
        Deletes++;
        _all.RemoveAll(existing => existing.Id == id);
        return Task.CompletedTask;
    }
}

/// <summary>A replica store over plain text: a copy reads as a goal when its content is
/// JSON naming the copy's id, as the SQLite store's document does.</summary>
internal sealed class InMemoryGoalReplicaStore : IGoalReplicaStore
{
    public List<GoalReplicaCopyDto> Rows { get; } = [];

    public Task<IReadOnlyList<GoalReplicaCopyDto>> ReadAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GoalReplicaCopyDto>>([.. Rows]);

    public Task<GoalReplicaCopyDto?> ReadAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.FirstOrDefault(row => row.Id == id));

    public Task<bool> TryWriteAsync(GoalReplicaCopyDto copy, CancellationToken cancellationToken = default)
    {
        if (!Reads(copy)) return Task.FromResult(false);

        Rows.RemoveAll(row => row.Id == copy.Id);
        Rows.Add(copy);
        return Task.FromResult(true);
    }

    private static bool Reads(GoalReplicaCopyDto copy)
    {
        try
        {
            using var document = JsonDocument.Parse(copy.Content);
            return document.RootElement.TryGetProperty("id", out var id) && id.GetGuid() == copy.Id;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>The goals the scenarios use: the requirements' "Customers get paid faster",
/// due on 31 October 2026.</summary>
internal static class MakeGoal
{
    public static readonly DateOnly Due = new(2026, 10, 31);

    public static readonly DateOnly Today = new(2026, 10, 17);

    public static Goal Named(string title = "Customers get paid faster", params GoalAttachment[] holds)
    {
        var goal = Assert.IsType<Ok<Goal>>(Goal.Create(new GoalId(Guid.NewGuid()), title, null, Due).Value).Value;
        foreach (var item in holds) goal = Assert.IsType<Ok<Goal>>(goal.Attach(item).Value).Value;
        return goal;
    }

    public static GoalAttachment Plan(string tag) => Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan(tag, Today).Value).Value;

    public static GoalAttachment Task(Guid id) => Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForTask(id, Today).Value).Value;

    public static GoalAttachment PullRequest(string repository, int number) =>
        Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest(repository, number, Today).Value).Value;
}
