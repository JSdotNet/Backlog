using Backlog.Modules.DevPc.Adapters.Disk;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Disk;

/// <summary>
/// Where a worktree's session logs are found, over temporary Claude and Copilot homes
/// (.devbook/domain/dev-pc-management/features.md#worktrees-in-use): Claude's project folder named
/// after the path, and each Copilot session whose <c>workspace.yaml</c> names the path.
/// </summary>
public sealed class SessionLogTimesTests : IDisposable
{
    private const string Worktree = @"D:\worktrees\Backlog\quiet-otter";

    private static readonly DateTimeOffset Written = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("devpcs-session-logs");

    private string ClaudeProjects => _temp.Combine("claude", "projects");

    private string CopilotSessions => _temp.Combine("copilot", "session-state");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_claude_log_is_found_in_the_project_folder_named_after_the_path()
    {
        WriteFile(Path.Combine(ClaudeProjects, "D--worktrees-Backlog-quiet-otter", "a1.jsonl"), Written);

        var writes = Times().WritesFor([Worktree]);

        Assert.Equal([Written], writes[Worktree]);
    }

    [Theory]
    [InlineData("cwd")]
    [InlineData("git_root")]
    public void A_copilot_session_is_found_by_the_path_its_workspace_names(string field)
    {
        var session = Path.Combine(CopilotSessions, "0012e2c7");
        WriteFile(Path.Combine(session, "workspace.yaml"), Written, $"id: 0012e2c7\n{field}: {Worktree}\nbranch: main\n");

        var writes = Times().WritesFor([Worktree]);

        Assert.Equal([Written], writes[Worktree]);
    }

    [Fact]
    public void Logs_of_other_folders_are_not_counted()
    {
        WriteFile(Path.Combine(ClaudeProjects, "D--worktrees-Backlog-quiet-otter-2", "a1.jsonl"), Written);
        WriteFile(Path.Combine(CopilotSessions, "s1", "workspace.yaml"), Written, @"cwd: D:\worktrees\Backlog\quiet-otter-2" + "\n");

        Assert.Empty(Times().WritesFor([Worktree]));
    }

    [Fact]
    public void Homes_that_are_not_there_find_nothing()
    {
        Assert.Empty(new SessionLogTimes(_temp.Combine("none"), _temp.Combine("none-either")).WritesFor([Worktree]));
    }

    private SessionLogTimes Times() => new(ClaudeProjects, CopilotSessions);

    private static void WriteFile(string path, DateTimeOffset written, string content = "{}")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, written.UtcDateTime);
    }
}
