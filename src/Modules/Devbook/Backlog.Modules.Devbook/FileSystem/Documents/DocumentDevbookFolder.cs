using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.FileSystem.Documents;

/// <summary>
/// A devbook folder that is a flat set of Markdown documents — a root document, its
/// siblings, a <c>##</c> chapter per subject — like <c>.design</c>, <c>.ai</c> and <c>.tech</c>; this
/// record is everything that differs between them.
/// </summary>
/// <param name="Key">The folder's settings key and conventional path, <c>.design</c>.</param>
/// <param name="AreaKey">The pane's section key, <c>design</c>, as the area strip, menu and atlas pass it.</param>
/// <param name="DisplayName">What a reader is shown, <c>Design</c>.</param>
/// <param name="Folder">The component library's name for it, which picks the status vocabulary.</param>
/// <param name="RootDocument">The file that opens the folder and sorts first, as the folder convention names it: <c>README.md</c>, <c>adoption-map.md</c> or <c>technology-graph.md</c>.</param>
public sealed record DocumentDevbookFolder(
    string Key,
    string AreaKey,
    string DisplayName,
    DevbookFolder Folder,
    string RootDocument)
{
    /// <summary>The design guidance: principles, tokens, interaction rules.</summary>
    public static DocumentDevbookFolder Design { get; } =
        new(".design", "design", "Design", DevbookFolder.Design, "README.md");

    /// <summary>
    /// The AI adoption record: how this project develops <em>with</em> AI, stage
    /// by stage. The root is the adoption map rather than a README, and the
    /// stage files are numbered so the flow orders itself behind it.
    /// </summary>
    public static DocumentDevbookFolder Ai { get; } =
        new(".ai", "ai", "AI", DevbookFolder.Ai, "adoption-map.md");

    /// <summary>The technology folder's files as written: the graph's root and a file per layer.</summary>
    public static DocumentDevbookFolder Technology { get; } =
        new(".tech", "tech", "Technology", DevbookFolder.Tech, "technology-graph.md");

    /// <summary>The folder's path prefix as a reference spells it, <c>.design/</c>.</summary>
    public string PathPrefix => Key + "/";

    /// <summary>The repository-relative path of a file in this folder, with the
    /// separators a reference uses.</summary>
    public string DocumentPath(string fileName) =>
        PathPrefix + fileName.Replace('\\', '/').TrimStart('/');
}
