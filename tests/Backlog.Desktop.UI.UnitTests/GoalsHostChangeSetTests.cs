using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Progress;
using Backlog.Modules.Progress;
using Backlog.Modules.Progress.Abstractions;
using Backlog.Modules.Progress.Abstractions.DataTransferObjects;
using Backlog.Modules.Progress.Abstractions.Services;
using Backlog.Modules.Progress.Extensions;
using Backlog.Modules.Progress.UI.Goals;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;
using Backlog.UI.Components.Progress;

using Backlog.Tests;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Goals view's writes name the person (local ADR 0071 §3), read back from the journal
/// the real goal and impediment stores write into this test's own <c>backlog.db</c>: an
/// edit of a goal and a move of an impediment are each one <c>person</c> change set, and
/// neither leaves an unknown-writer one.
/// <para>
/// The module is the real one over the real stores; only the stand-up the board draws and
/// the iteration setting are the doubles <see cref="GoalsHostTests"/> uses, since what is
/// under test is where the writes land, not what the board reads.
/// </para>
/// </summary>
public sealed class GoalsHostChangeSetTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _temp = new("goals-host-change-set-tests");
    private readonly BunitContext _context = new();
    private readonly GoalsHostTests.FakeStandUp _standUp = new();

    public GoalsHostChangeSetTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton(TimeProvider.System);
        _context.Services.AddSingleton<IGoalRepository>(new SqliteGoalRepository(_temp.Path));
        _context.Services.AddSingleton<IImpedimentRepository>(new SqliteImpedimentRepository(_temp.Path));
        _context.Services.AddSingleton<IProgressTaskSource>(new NoTasks());
        _context.Services.AddSingleton<IIterationSettings>(new GoalsHostTests.FakeIterationSettings());
        _context.Services.AddSingleton<IGoalPullRequestReader>(new GoalsHostTests.FakePullRequests());
        _context.Services.AddProgressModule();
        // The board's reading is the double's, registered after the module's own.
        _context.Services.AddSingleton<IStandUp>(_standUp);
    }

    public void Dispose()
    {
        _context.Dispose();
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    [Fact]
    public async Task A_goal_edit_is_one_person_change_set_and_no_unknown_writer_one()
    {
        var goal = await SeedGoalAsync("Customers get paid faster");
        Board(goal);
        var before = await LastSequenceAsync();

        var host = Render();
        var title = $"[data-testid='goals-board-goal-{goal}-title'] input";
        host.WaitForAssertion(() => host.Find(title));

        // Awaited, so the gesture's write and the read after it have run before the journal is read.
        await host.Find(title).ChangeAsync(new ChangeEventArgs { Value = "Customers paid sooner" });

        var rows = await RowsAfterAsync(before, row => row.DocumentKind == "goal");
        var row = Assert.Single(rows);
        Assert.Equal(goal.ToString("D"), row.DocumentId, ignoreCase: true);
        Assert.Equal("person", row.ActorKind);
        Assert.Equal("editing a goal", row.Label);
        Assert.DoesNotContain(await RowsAfterAsync(before), written => written.ActorKind == "unknown");
        Assert.Null(ChangeContext.Current);
    }

    [Fact]
    public async Task An_impediments_state_change_is_one_person_change_set_and_no_unknown_writer_one()
    {
        var goal = await SeedGoalAsync("Customers get paid faster");
        var impediment = await SeedImpedimentAsync("Bank sample files missing");
        Board(goal, new StandUpImpedimentDto(impediment, "Bank sample files missing", ImpedimentState.New, null, 0, null, goal, "Customers get paid faster"));
        var before = await LastSequenceAsync();

        var host = Render();
        var picker = $"[data-testid='goals-board-stand-up-impediment-{impediment}-state'] select";
        host.WaitForAssertion(() => host.Find(picker));

        await host.Find(picker).ChangeAsync(new ChangeEventArgs { Value = nameof(StandUpImpedimentState.Reported) });

        var rows = await RowsAfterAsync(before, row => row.DocumentKind == "impediment");
        var row = Assert.Single(rows);
        Assert.Equal(impediment.ToString("D"), row.DocumentId, ignoreCase: true);
        Assert.Equal("person", row.ActorKind);
        Assert.Equal("moving an impediment", row.Label);
        Assert.DoesNotContain(await RowsAfterAsync(before), written => written.ActorKind == "unknown");
        Assert.Null(ChangeContext.Current);
    }

    /// <summary>The stand-up the board draws: the seeded goal, and the impediment when given.</summary>
    private void Board(Guid goal, StandUpImpedimentDto? impediment = null) =>
        _standUp.Reading = _standUp.Reading with
        {
            Goals = [new StandUpGoalDto(goal, "Customers get paid faster", new DateOnly(2026, 10, 30), new GoalProgressDto(0, 0, 0, 0, 0, 0), GoalStanding.OnTrack, null)],
            Planned = [],
            Impediments = impediment is null ? [] : [impediment],
        };

    private IRenderedComponent<GoalsHost> Render() =>
        _context.Render<GoalsHost>(p => p.Add(c => c.Candidates, () => new GoalsCandidates([], [], [])));

    /// <summary>A goal stored under a change set of the test's own, so the seed is never
    /// mistaken for the gesture's writes.</summary>
    private async Task<Guid> SeedGoalAsync(string title)
    {
        using var scope = _context.Services.CreateScope();
        using (ChangeContext.Begin(ChangeActor.System, "seeding the test"))
        {
            var created = await scope.ServiceProvider.GetRequiredService<IGoals>()
                .CreateAsync(new SetGoalRequest(title, null, new DateOnly(2026, 10, 30)), Ct);
            return Assert.IsType<Ok<GoalDto>>(created.Value).Value.Id;
        }
    }

    private async Task<Guid> SeedImpedimentAsync(string title)
    {
        using var scope = _context.Services.CreateScope();
        using (ChangeContext.Begin(ChangeActor.System, "seeding the test"))
        {
            var raised = await scope.ServiceProvider.GetRequiredService<IImpediments>()
                .RaiseAsync(new RaiseImpedimentRequest(title), Ct);
            return Assert.IsType<Ok<ImpedimentDto>>(raised.Value).Value.Id;
        }
    }

    private async Task<long> LastSequenceAsync() =>
        (await ReadAsync()).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

    /// <summary>The rows written after <paramref name="before"/>, once one matching
    /// <paramref name="awaited"/> has landed: the write runs on the renderer, after the
    /// change event returns.</summary>
    private async Task<IReadOnlyList<JournalRow>> RowsAfterAsync(long before, Func<JournalRow, bool>? awaited = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var rows = (await ReadAsync()).Where(row => row.Sequence > before).ToList();
            if (awaited is null) return rows;

            var matching = rows.Where(awaited).ToList();
            if (matching.Count > 0 || DateTime.UtcNow > deadline) return matching;

            await Task.Delay(20, Ct);
        }
    }

    /// <summary>The journal's revisions with the change set each belongs to, straight from
    /// the database the stores write.</summary>
    private Task<IReadOnlyList<JournalRow>> ReadAsync() =>
        JournalRows.ReadAsync(SqliteTaskRepository.DatabasePathFor(_temp.Path), Ct);

    /// <summary>No tasks: the goal and impediment writes read none.</summary>
    private sealed class NoTasks : IProgressTaskSource
    {
        public Task<IReadOnlyList<ProgressTaskDto>> ReadAsync(ProgressTaskQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProgressTaskDto>>([]);
    }
}
