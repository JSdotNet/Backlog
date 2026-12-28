using Backlog.Desktop.Composition.Shell;
using System.Text.Json;

using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Tasks views' choices in the shell's navigation file: the Board's columns, per
/// device. The list keeps no Plans / Flat choice any more — it always draws the plan
/// rail (local ADR 0097 §13) — so a <c>tasksGrouping</c> an older build wrote is read
/// without error and never written again.
/// </summary>
public sealed class ShellTasksViewPreferencesTests
{
    [Fact]
    public void The_Boards_columns_are_written_by_name_and_read_back_at_the_next_start()
    {
        using var file = new TempShellNavigationFile();

        new ShellTasksViewPreferences(new ShellNavigationStore(file.Path)).SetBoardGrouping(TaskBoardGrouping.Plan);

        using (var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path)))
            Assert.Equal("Plan", written.RootElement.GetProperty("boardColumns").GetString());

        Assert.Equal(TaskBoardGrouping.Plan, new ShellTasksViewPreferences(new ShellNavigationStore(file.Path)).BoardGrouping);
    }

    [Fact]
    public void The_arranged_plans_are_read_back_at_the_next_start_and_none_arranged_writes_no_key()
    {
        using var file = new TempShellNavigationFile();
        var preferences = new ShellTasksViewPreferences(new ShellNavigationStore(file.Path));

        preferences.SetBoardGrouping(TaskBoardGrouping.Plan);
        using (var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path)))
        {
            Assert.False(written.RootElement.TryGetProperty("planOrder", out _));
            Assert.False(written.RootElement.TryGetProperty("plansForLater", out _));
        }

        preferences.SetPlanArrangement(new PlanArrangement(["beta", "alpha"], ["gamma"]));

        var restarted = new ShellTasksViewPreferences(new ShellNavigationStore(file.Path)).PlanArrangement;
        Assert.Equal(["beta", "alpha"], restarted.Order);
        Assert.Equal(["gamma"], restarted.Later);
    }

    [Theory]
    [InlineData("Flat")]
    [InlineData("Plans")]
    public void A_stored_list_grouping_is_read_without_error_and_dropped_at_the_next_write(string stored)
    {
        using var file = new TempShellNavigationFile();
        File.WriteAllText(file.Path, $$"""{"tasksGrouping":"{{stored}}","boardColumns":"Priority"}""");

        var preferences = new ShellTasksViewPreferences(new ShellNavigationStore(file.Path));

        Assert.Equal(TaskBoardGrouping.Priority, preferences.BoardGrouping);

        preferences.SetBoardGrouping(TaskBoardGrouping.Repository);

        using var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(file.Path));
        Assert.False(written.RootElement.TryGetProperty("tasksGrouping", out _));
        Assert.Equal("Repository", written.RootElement.GetProperty("boardColumns").GetString());
    }
}
