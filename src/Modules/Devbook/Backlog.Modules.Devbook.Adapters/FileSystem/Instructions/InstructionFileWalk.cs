using System.IO.Enumeration;

using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.FileSystem.Instructions;

/// <summary>
/// How the instructions area walks a repository: which directories it never
/// enters, and an enumeration that turns back at them. Discovery and the path picker
/// share it, so both skip version control, editor state, build output, dependencies and
/// Claude Code's worktrees alike, pruning during the walk rather than filtering after it.
/// </summary>
internal static class InstructionFileWalk
{
    /// <summary>Version control, editor state, build output, dependencies. Skipped
    /// by name wherever they sit.</summary>
    /// <remarks>
    /// The names themselves are <see cref="DevbookInstructionSources"/>'s, not
    /// this file's, since a second reader arrived that never walks anything: the
    /// MCP tool decides from a path alone whether a client may read it, and a
    /// walker and a reader disagreeing about what a build output is would be the
    /// hole. Forwarded rather than moved outright so every caller of this keeps
    /// asking the walk.
    /// </remarks>
    public static string[] ExcludedDirectoryNames => DevbookInstructionSources.ExcludedDirectoryNames;

    /// <summary>
    /// Claude Code's worktrees, each a whole checkout of the repository under the
    /// folder this walks for instructions. Read as part of the clone they counted
    /// every instruction file once per worktree and every dependency's readme
    /// besides — and they are skipped by position rather than by name, because a
    /// repository is free to have a folder called <c>worktrees</c> of its own.
    /// </summary>
    public const string ClaudeWorktrees = DevbookInstructionSources.ClaudeWorktrees;

    /// <summary>Whether a directory of this name is one the walk never enters.</summary>
    public static bool IsExcludedName(string name) => DevbookInstructionSources.IsExcludedName(name);

    /// <summary>
    /// Whether the walk goes into <paramref name="directory"/>, a directory below
    /// <paramref name="root"/>.
    /// </summary>
    public static bool Descends(string root, string directory) =>
        DevbookInstructionSources.Descends(root, directory);

    /// <summary>
    /// Every file under <paramref name="directory"/> whose name matches
    /// <paramref name="pattern"/>, without ever entering a directory
    /// <see cref="Descends"/> refuses. The same names
    /// <c>Directory.EnumerateFiles</c> would have returned for the directories
    /// that are walked: hidden and system entries included, unreadable ones
    /// skipped rather than thrown, matched the way the platform matches names.
    /// </summary>
    public static IEnumerable<string> EnumerateFiles(string root, string directory, string pattern)
    {
        var ignoreCase = !OperatingSystem.IsLinux();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
            MatchType = MatchType.Simple
        };

        return new FileSystemEnumerable<string>(directory, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                !entry.IsDirectory && FileSystemName.MatchesSimpleExpression(pattern, entry.FileName, ignoreCase),
            ShouldRecursePredicate = (ref FileSystemEntry entry) => Descends(root, entry.ToFullPath())
        };
    }
}
