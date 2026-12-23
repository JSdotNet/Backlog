using System.Text.RegularExpressions;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Disk;

/// <summary>
/// When a worktree's Claude and Copilot session logs were last written, read from the files' write
/// times alone. Claude keeps a folder per path under <c>projects</c>, named after the path with every
/// character but a letter or digit made <c>-</c>; Copilot keeps a folder per session under
/// <c>session-state</c> whose <c>workspace.yaml</c> names its <c>cwd</c> and <c>git_root</c>. Both are
/// the tools' own behaviour, which neither documents.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#worktrees-in-use</remarks>
public sealed partial class SessionLogTimes : ISessionLogTimes
{
    private readonly string _claudeProjects;
    private readonly string _copilotSessions;

    /// <param name="claudeProjects">Claude's <c>projects</c> folder.</param>
    /// <param name="copilotSessions">Copilot CLI's <c>session-state</c> folder.</param>
    public SessionLogTimes(string claudeProjects, string copilotSessions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claudeProjects);
        ArgumentException.ThrowIfNullOrWhiteSpace(copilotSessions);

        _claudeProjects = claudeProjects;
        _copilotSessions = copilotSessions;
    }

    /// <summary>The current user's homes: <c>CLAUDE_CONFIG_DIR</c> and <c>COPILOT_HOME</c> when set, else
    /// <c>.claude</c> and <c>.copilot</c> in the user's profile.</summary>
    public static SessionLogTimes ForCurrentUser()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var claude = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } claudeHome ? claudeHome : Path.Combine(profile, ".claude");
        var copilot = Environment.GetEnvironmentVariable("COPILOT_HOME") is { Length: > 0 } copilotHome ? copilotHome : Path.Combine(profile, ".copilot");

        return new SessionLogTimes(Path.Combine(claude, "projects"), Path.Combine(copilot, "session-state"));
    }

    public IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> WritesFor(IReadOnlyCollection<string> worktrees)
    {
        ArgumentNullException.ThrowIfNull(worktrees);

        var writes = new Dictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);
        var byPath = worktrees.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(Normalize, path => path, StringComparer.OrdinalIgnoreCase);

        foreach (var (normalized, path) in byPath)
        {
            if (Newest(Path.Combine(_claudeProjects, ClaudeFolderName(normalized)), "*.jsonl", SearchOption.AllDirectories) is { } written)
            {
                Add(writes, path, written);
            }
        }

        foreach (var session in Folders(_copilotSessions))
        {
            var named = CopilotPaths(Path.Combine(session, "workspace.yaml"));
            foreach (var match in named.Where(byPath.ContainsKey).Select(normalized => byPath[normalized]).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Newest(session, "*", SearchOption.TopDirectoryOnly) is { } written)
                {
                    Add(writes, match, written);
                }
            }
        }

        return writes.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<DateTimeOffset>)pair.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The folder name Claude Code gives the project at <paramref name="path"/>.</summary>
    internal static string ClaudeFolderName(string path) => NotLetterOrDigit().Replace(path, "-");

    private static void Add(Dictionary<string, List<DateTimeOffset>> writes, string path, DateTimeOffset written)
    {
        if (!writes.TryGetValue(path, out var list)) writes[path] = list = [];
        list.Add(written);
    }

    /// <summary>The <c>cwd</c> and <c>git_root</c> a session's workspace names, normalized; empty when it cannot be read.</summary>
    private static IReadOnlyList<string> CopilotPaths(string workspace)
    {
        try
        {
            if (!File.Exists(workspace)) return [];

            return
            [
                .. File.ReadLines(workspace)
                    .Select(line => WorkspaceField().Match(line))
                    .Where(match => match.Success)
                    .Select(match => Normalize(match.Groups["value"].Value.Trim().Trim('"', '\'')))
                    .Where(value => value.Length > 0)
            ];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IEnumerable<string> Folders(string root)
    {
        try
        {
            return Directory.Exists(root) ? Directory.GetDirectories(root) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The newest write of a file matching <paramref name="pattern"/> in <paramref name="folder"/>; null when none.</summary>
    private static DateTimeOffset? Newest(string folder, string pattern, SearchOption depth)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;

            var newest = new DirectoryInfo(folder)
                .EnumerateFiles(pattern, new EnumerationOptions { RecurseSubdirectories = depth is SearchOption.AllDirectories, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .Select(file => (DateTime?)file.LastWriteTimeUtc)
                .Max();

            return newest is { } utc ? new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Normalize(string path) => path.Trim().Replace('/', '\\').TrimEnd('\\');

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NotLetterOrDigit();

    [GeneratedRegex(@"^\s*(cwd|git_root)\s*:\s*(?<value>.+)$")]
    private static partial Regex WorkspaceField();
}
