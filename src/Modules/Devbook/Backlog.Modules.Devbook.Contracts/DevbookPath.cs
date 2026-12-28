using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// The one comparison every Devbook panel selects a chapter by: whether a document's
/// path is, or ends on a segment boundary with, the path somebody asked for, both sides
/// normalised. <see cref="Normalize"/> drops every leading dot and slash, so
/// <c>.arc42/05.md</c> and <c>arc42/05.md</c> meet; <see cref="NormalizeKeepingDotFolder"/>
/// trims only <c>./</c> or <c>/</c>, since in <c>.github</c> the dot is the name.
/// </summary>
public static class DevbookPath
{
    /// <summary>
    /// A Devbook area path with forward slashes and no leading <c>.</c> or <c>/</c>:
    /// <c>.arc42\adr\0001.md</c> and <c>./arc42/adr/0001.md</c> both become
    /// <c>arc42/adr/0001.md</c>.
    /// </summary>
    public static string Normalize(string? path) =>
        path is null ? string.Empty : path.Replace('\\', '/').TrimStart('.', '/');

    /// <summary>
    /// A path with forward slashes and no leading <c>./</c> or <c>/</c>, but with the
    /// dot of a dot folder kept: <c>./.github\copilot-instructions.md</c> becomes
    /// <c>.github/copilot-instructions.md</c>.
    /// </summary>
    public static string NormalizeKeepingDotFolder(string? path) => DevbookPaths.NormalizeKeepingDotFolder(path);

    /// <summary>
    /// Whether <paramref name="candidate"/>, a Devbook area document, is the chapter
    /// <paramref name="selected"/> names, under <see cref="Normalize"/> and whichever
    /// spelling of its folder each side has (<see cref="DevbookPaths.ConventionalPath"/>).
    /// </summary>
    public static bool Matches(string? candidate, string? selected) =>
        SuffixMatches(Normalize(candidate), Normalize(selected))
        || SuffixMatches(Normalize(DevbookPaths.ConventionalPath(candidate)), Normalize(DevbookPaths.ConventionalPath(selected)));

    /// <summary>
    /// Whether <paramref name="candidate"/>, an instruction source, is the document
    /// <paramref name="selected"/> names, under <see cref="NormalizeKeepingDotFolder"/>.
    /// </summary>
    public static bool MatchesKeepingDotFolder(string? candidate, string? selected) =>
        SuffixMatches(NormalizeKeepingDotFolder(candidate), NormalizeKeepingDotFolder(selected));

    private static bool SuffixMatches(string candidate, string selected) =>
        string.Equals(candidate, selected, StringComparison.OrdinalIgnoreCase)
        || candidate.EndsWith($"/{selected}", StringComparison.OrdinalIgnoreCase);
}
