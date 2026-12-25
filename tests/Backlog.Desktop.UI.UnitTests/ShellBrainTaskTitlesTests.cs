using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.UI.Tasks;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>What the shell answers for a task a Brain note names; a null title draws the chip
/// as "not in this backlog", with nothing to press.</summary>
public sealed class ShellBrainTaskTitlesTests : IDisposable
{
    private const string Unknown = "6F9619FF-8B86-D011-B42D-00C04FC964FF";

    private readonly TemporaryDirectory _temp = new("backlog-brain-task-titles");
    private readonly TasksDesktopState _state;

    public ShellBrainTaskTitlesTests()
    {
        var workspace = new WorkspaceSettingsStore(_temp.Path, _temp.Combine("settings.json"));
        Assert.Null(workspace.TryUseRoot(_temp.Combine("workspace")));
        _state = TasksTestHost.StateFor(workspace, new GitHubIntegration(new GitHubSettingsStore(_temp.Combine("github.json")), new StubGitHubClient(), new StubProbe()));
    }

    [Fact]
    public async Task A_window_that_follows_the_list_titles_a_task_it_holds()
    {
        var id = await WriteTaskAsync();

        Assert.Equal("Call the plumber", new ShellBrainTaskTitles(_state).TitleFor(id));
    }

    [Fact]
    public async Task A_window_that_follows_the_list_knows_no_title_for_a_task_it_lacks()
    {
        await WriteTaskAsync();

        Assert.Null(new ShellBrainTaskTitles(_state).TitleFor(Unknown));
    }

    [Fact]
    public void A_note_read_in_a_Devbook_window()
    {
        _state.FollowsTaskList = false;

        Assert.Equal(Unknown, new ShellBrainTaskTitles(_state).TitleFor(Unknown));
    }

    [Fact]
    public void A_value_that_is_no_task_id_has_no_title_in_any_window()
    {
        _state.FollowsTaskList = false;

        Assert.Null(new ShellBrainTaskTitles(_state).TitleFor("call the plumber"));
    }

    public void Dispose()
    {
        _state.Dispose();
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    private async Task<string> WriteTaskAsync()
    {
        await _state.InitializeAsync();
        _state.NewRow();
        var row = _state.Rows[^1];
        _state.OnRawTextInput(row, "# Call the plumber\n`task`\n");
        await _state.EndEditAsync(row);
        return row.Id!.Value.ToString();
    }
}
