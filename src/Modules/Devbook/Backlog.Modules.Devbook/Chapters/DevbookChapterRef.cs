namespace Backlog.Modules.Devbook.Chapters;

/// <summary>
/// Which devbook chapter is being edited: the area, the folder that bounds it, and
/// where it sits beneath — the root travels with the path, since the same relative path
/// is a different file under a different root.
/// </summary>
/// <param name="AreaKey">The knowledge area, as the area catalog names it —
/// <c>arc42</c>, <c>domain</c>, <c>tech</c>, <c>design</c>, <c>instructions</c>.</param>
/// <param name="RootPath">The containment boundary: the resolved folder for the
/// area, or the repository root for instructions.</param>
/// <param name="RelativePath">Where the chapter sits beneath
/// <paramref name="RootPath"/>, with forward slashes and no area prefix.</param>
/// <param name="CanEdit">Whether this chapter may be written to; false under a branch
/// snapshot, whose next fetch would discard an edit (local ADR 0089 §3). Defaults to true.</param>
public sealed record DevbookChapterRef(string AreaKey, string RootPath, string RelativePath, bool CanEdit = true)
{
    /// <summary>
    /// Where the chapter is on disk; meaningful only while it stays under
    /// <see cref="RootPath"/>. The resolver and the writer check containment, not this property.
    /// </summary>
    public string FullPath => Path.GetFullPath(Path.Combine(RootPath, RelativePath));
}
