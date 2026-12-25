using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.UI.Tasks;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>Which tasks the shell hands the Devbook's Domain view for one repository.</summary>
public sealed class ShellDevbookTaskReferencesTests : IDisposable
{
    private const string Chapter = ".devbook/domain/work/domain.md#task";

    private readonly TemporaryDirectory _temp = new("backlog-devbook-task-references");
    private TasksDesktopState? _state;

    [Fact]
    public async Task A_window_that_follows_the_list_hands_over_the_tasks_filed_to_the_repository()
    {
        var state = await WithAReferringTaskAsync();

        Assert.Equal([Chapter], Assert.Single(new ShellDevbookTaskReferences(state).For("backlog")).References);
    }

    [Fact]
    public async Task A_window_that_stopped_following_the_list_hands_over_no_task_it_still_holds()
    {
        var state = await WithAReferringTaskAsync();

        state.FollowsTaskList = false;

        Assert.Empty(new ShellDevbookTaskReferences(state).For("backlog"));
        Assert.Single(state.Rows);
    }

    public void Dispose()
    {
        _state?.Dispose();
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    private async Task<TasksDesktopState> WithAReferringTaskAsync()
    {
        var workspace = new WorkspaceSettingsStore(_temp.Path, _temp.Combine("settings.json"));
        Assert.Null(workspace.TryUseRoot(_temp.Combine("workspace")));

        var settings = new GitHubSettingsStore(_temp.Combine("github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(settings.SetRepositories(repositories).Value);

        var state = TasksTestHost.StateFor(workspace, new GitHubIntegration(settings, new StubGitHubClient(), new StubProbe()));
        _state = state;
        await state.InitializeAsync();

        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Point at the chapter\n`task` `repo:backlog`\n");
        await state.EndEditAsync(row);
        await state.SetDevbookReferencesAsync(row, [Chapter]);
        return state;
    }
}
