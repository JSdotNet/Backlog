using System.Globalization;

using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.UI.Components.Tasks;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The rows the pane keeps for its flat list between renders: what drawing them costs
/// (<c>.devbook/design/interaction-guidelines.md#press-feedback</c>), and that a kept row
/// never outlives what it was read from.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksPaneKeptRowsTests
{
    private const string Subject = "# Subject\n`task` `!ready`\n";

    private static readonly DateTimeOffset Noon = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid NewId = new("11111111-1111-1111-1111-111111111111");

    private static readonly Guid StepOfPlanTwo = new("22222222-2222-2222-2222-222222222222");

    // --- What a render costs -----------------------------------------------------

    /// <summary>Bytes, not time: a count is the same on every machine.</summary>
    [Fact]
    public async Task A_finished_row_adds_next_to_nothing_to_a_render_however_many_open_rows_are_drawn()
    {
        const int fewer = 200;
        const int more = 2000;
        const double smallPerFinishedRow = 200;

        // Under the 160 that 20 more open rows would add if each copied one reference per
        // finished row, and well over what a buffer growing in one render does.
        const double smallRise = 100;

        var withFewOpen = await BytesPerFinishedRowAsync(open: 5, fewer, more);
        var withManyOpen = await BytesPerFinishedRowAsync(open: 25, fewer, more);

        Assert.True(
            withFewOpen < smallPerFinishedRow && withManyOpen - withFewOpen < smallRise,
            string.Create(CultureInfo.InvariantCulture, $"Bytes per added finished row: {withFewOpen:F0} with 5 open rows, {withManyOpen:F0} with 25."));
    }

    private static async Task<double> BytesPerFinishedRowAsync(int open, int fewer, int more) =>
        (double)(await BytesOfOneRenderAsync(open, more) - await BytesOfOneRenderAsync(open, fewer)) / (more - fewer);

    /// <remarks>The finished rows stand first, so a search for an open row passes all of them.</remarks>
    private static async Task<long> BytesOfOneRenderAsync(int open, int finished)
    {
        using var host = await HostAsync(
        [
            .. Enumerable.Range(0, finished).Select(i => $"# Done {i}\n`task` `!done` `completed:2026-09-22`\n"),
            .. Enumerable.Range(0, open).Select(i => $"# Open {i}\n`task` `!ready`\n")
        ]);
        var pane = host.Render();
        Assert.Equal(open + finished, List(pane).Tasks.Count);
        pane.Render();

        // The least of a few, so a buffer that happens to grow in one of them is not read
        // as the cost of a row.
        return Enumerable.Range(0, 3).Min(_ =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            pane.Render();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    [Fact]
    public async Task A_render_that_changed_no_row_hands_the_list_the_rows_it_already_had()
    {
        using var host = await HostAsync([Subject, "# Other\n`task` `!ready`\n"]);
        var pane = host.Render();
        var tasks = List(pane).Tasks;
        var universe = List(pane).Universe;

        pane.Render();

        Assert.Same(tasks, List(pane).Tasks);
        Assert.Same(universe, List(pane).Universe);
    }

    // --- A kept row is never stale -------------------------------------------------

    private sealed record Stage(TasksPaneHost Host, IRenderedComponent<TasksPane> Pane, EntryRow Row, FakeTimeProvider Clock);

    /// <summary>One thing a drawn row is read from: the subject's text, the change, and what
    /// the row says before and after it.</summary>
    private sealed record Input(string Text, Func<Stage, Task> Change, Func<TaskRow, string?> Read, string? Before, string? After);

    private static readonly Dictionary<string, Input> Inputs = new(StringComparer.Ordinal)
    {
        ["the text"] = new(
            Subject,
            stage => Do(() => stage.Row.RawText = "# Renamed\n`task` `!ready`\n"),
            row => row.Title, "Subject", "Renamed"),
        ["the body being typed"] = new(
            Subject,
            stage => Do(() => stage.Host.State.ChangeBody(stage.Row, "## Pack\n")),
            row => row.StepCount.ToString(CultureInfo.InvariantCulture), "0", "1"),
        ["the id"] = new(
            Subject,
            stage => Do(() => stage.Row.Id = NewId),
            row => (row.Id == NewId.ToString()).ToString(), "False", "True"),
        ["the import plan"] = new(
            "# Subject\n`task` `!ready` `after:step-1`\n",
            stage => Do(() => stage.Row.ImportPlanId = "plan-two"),
            row => row.DependsOnList.Single(), "step-1", StepOfPlanTwo.ToString()),
        ["the title being typed"] = new(
            Subject,
            async stage =>
            {
                await PreviewTitleAsync(stage, "Draf");
                await PreviewTitleAsync(stage, "Drafted");
            },
            row => row.Title, "Subject", "Drafted"),
        ["today"] = new(
            "# Subject\n`task` `!ready` `myday:2026-10-02` `at:10:45` `for:45m`\n",
            stage => Do(() => stage.Clock.Advance(TimeSpan.FromDays(1))),
            row => row.Agenda, "10:45–11:30", null),
        ["Clear My Day overnight"] = new(
            "# Subject\n`task` `!ready` `myday:2026-10-01`\n",
            stage => Do(() => Assert.Null(stage.Host.MyDay.SetClearsOvernight(false))),
            row => row.InMyDay.ToString(), "False", "True"),
        ["the item it follows"] = new(
            Subject,
            stage => Do(() =>
            {
                stage.Row.SourceRef = new SourceRef(
                    "github", "JSdotNet/Backlog", "issue-42", "https://github.com/JSdotNet/Backlog/issues/42", "#42",
                    assignee: null, sourceState: "open", sourceUpdatedAt: DateTimeOffset.UnixEpoch);
                stage.Host.State.SetSelectionMode(true);
            }),
            row => row.Source?.Label, null, "#42"),
    };

    public static TheoryData<string> InputNames => [.. Inputs.Keys];

    [Theory]
    [MemberData(nameof(InputNames))]
    public async Task A_kept_row_follows(string input)
    {
        var (text, change, read, before, after) = Inputs[input];
        var clock = new FakeTimeProvider(Noon);
        using var host = await HostAsync([text], clock);
        host.State.Rows.Add(new EntryRow { Id = Guid.NewGuid(), RawText = "# Step\n`task` `!ready` `id:step-1`\n", ImportPlanId = "plan-one" });
        host.State.Rows.Add(new EntryRow { Id = StepOfPlanTwo, RawText = "# Step\n`task` `!ready` `id:step-1`\n", ImportPlanId = "plan-two" });
        host.State.SetMyDayFilter(null);
        var row = host.State.Rows[0];
        await host.State.SelectAsync(row);
        var pane = host.Render();
        Assert.Equal((before, before), (read(List(pane).Tasks[0]), read(List(pane).Universe![0])));

        await pane.InvokeAsync(() => change(new Stage(host, pane, row, clock)));
        pane.Render();

        Assert.Equal((after, after), (read(List(pane).Tasks[0]), read(List(pane).Universe![0])));
    }

    [Fact]
    public async Task The_kept_rows_follow_the_filters()
    {
        using var host = await HostAsync([Subject, "# Planned\n`task` `!ready` `myday:2026-10-02`\n"]);
        var pane = host.Render();
        Assert.Equal(["Subject", "Planned"], List(pane).Tasks.Select(task => task.Title));

        await pane.InvokeAsync(() => host.State.SetMyDayFilter(new DateOnly(2026, 10, 2)));
        pane.Render();

        Assert.Equal(["Planned"], List(pane).Tasks.Select(task => task.Title));
    }

    /// <summary>A removal, because a new row moves <see cref="EntryRow.EditStamp"/> by itself.</summary>
    [Fact]
    public async Task The_kept_universe_follows_a_removed_entry()
    {
        using var host = await HostAsync([Subject, "# Removed\n`task` `!ready`\n"]);
        var pane = host.Render();
        Assert.Equal(["Subject", "Removed"], List(pane).Universe!.Select(task => task.Title));

        host.State.Rows.RemoveAt(1);
        pane.Render();

        Assert.Equal(["Subject"], List(pane).Universe!.Select(task => task.Title));
    }

    private static Task Do(Action act)
    {
        act();
        return Task.CompletedTask;
    }

    private static Task PreviewTitleAsync(Stage stage, string title) =>
        stage.Pane.FindComponent<TaskPanel>().Instance.OnRenamePreview.InvokeAsync(title);

    private static TaskListView List(IRenderedComponent<TasksPane> pane) => pane.FindComponent<TaskListView>().Instance;

    /// <summary>A pane's world over rows put straight in the list, as if just read, on a
    /// clock standing at noon on 2 October 2026.</summary>
    private static async Task<TasksPaneHost> HostAsync(IEnumerable<string> texts, FakeTimeProvider? clock = null)
    {
        var host = await TasksPaneHost.CreateAsync();
        host.Context.Services.AddSingleton<TimeProvider>(clock ?? new FakeTimeProvider(Noon));
        host.State.Rows.AddRange(texts.Select(text => new EntryRow { Id = Guid.NewGuid(), RawText = text }));
        host.State.SetMyDayFilter(null);
        return host;
    }
}
