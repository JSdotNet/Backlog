using Backlog.Infrastructure.Copilot.SessionState;

namespace Backlog.Infrastructure.Copilot.UnitTests;

/// <summary>
/// What <see cref="CopilotWorkspaces"/> reads out of Copilot's <c>session-state</c>
/// folder: the descriptor's own fields, the folder name when the id is missing, the
/// count of what was found against the cap, and nothing when the folder is absent.
/// The mapping onto a session row is the Sessions adapters' and tested there.
/// </summary>
public sealed class CopilotWorkspacesTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "copilot-workspaces-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_home)) Directory.Delete(_home, recursive: true);
    }

    [Fact]
    public async Task No_session_state_folder_reads_nothing()
    {
        var reading = await CopilotWorkspaces.ReadAsync(_home, null, null, TestContext.Current.CancellationToken);

        Assert.Empty(reading.Workspaces);
        Assert.Equal(0, reading.Found);
    }

    [Fact]
    public async Task A_descriptor_is_read_as_Copilot_states_it()
    {
        Given("abc", """
            id: abc
            cwd: D:\Repos\Backlog
            git_root: D:\Repos
            repository: "JSdotNet/Backlog"
            branch: main
              nested: ignored
            created_at: 2026-01-02T03:04:05Z
            updated_at: 2026-01-02T04:04:05Z
            """);

        var reading = await CopilotWorkspaces.ReadAsync(_home, null, null, TestContext.Current.CancellationToken);

        var workspace = Assert.Single(reading.Workspaces);
        Assert.Equal("abc", workspace.Id);
        Assert.Equal(@"D:\Repos\Backlog", workspace.Cwd);
        Assert.Equal(@"D:\Repos", workspace.GitRoot);
        Assert.Equal("JSdotNet/Backlog", workspace.Repository);
        Assert.Equal("main", workspace.Branch);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), workspace.CreatedAt);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 4, 4, 5, TimeSpan.Zero), workspace.UpdatedAt);
    }

    [Fact]
    public async Task A_descriptor_without_an_id_takes_its_folder_name()
    {
        Given("folder-id", "branch: main");

        var reading = await CopilotWorkspaces.ReadAsync(_home, null, null, TestContext.Current.CancellationToken);

        Assert.Equal("folder-id", Assert.Single(reading.Workspaces).Id);
    }

    [Fact]
    public async Task Every_descriptor_is_counted_and_only_the_newest_read()
    {
        for (var index = 0; index < 3; index++)
        {
            var path = Given($"s{index}", $"id: s{index}");
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, index, 0, 0, DateTimeKind.Utc));
        }

        var reading = await CopilotWorkspaces.ReadAsync(_home, null, 2, TestContext.Current.CancellationToken);

        Assert.Equal(3, reading.Found);
        Assert.Equal(["s2", "s1"], reading.Workspaces.Select(workspace => workspace.Id));
    }

    [Fact]
    public async Task A_horizon_keeps_the_descriptors_written_at_or_after_it()
    {
        var old = Given("old", "id: old");
        File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var fresh = Given("fresh", "id: fresh");
        File.SetLastWriteTimeUtc(fresh, new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));

        var reading = await CopilotWorkspaces.ReadAsync(
            _home, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), null, TestContext.Current.CancellationToken);

        Assert.Equal(1, reading.Found);
        Assert.Equal("fresh", Assert.Single(reading.Workspaces).Id);
    }

    private string Given(string folder, string yaml)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_home, "session-state", folder));
        var path = Path.Combine(directory.FullName, "workspace.yaml");
        File.WriteAllText(path, yaml);
        return path;
    }
}
