using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Mcp;

/// <summary>
/// The modules' DTOs as this project's payloads, in one place.
/// <para>
/// One file rather than a static method beside each tool, because the projection
/// is the thing most likely to be copied badly: two tools answer with an entry
/// and both have to answer with the same entry.
/// </para>
/// </summary>
internal static class Projections
{
    internal static KnowledgeContextPayload KnowledgeContext(DevbookFolderSetting folder, DevbookFolderLocation location, bool reviewFolder = false) => new(
        folder.Key,
        folder.DisplayName,
        location.Folder?.EffectivePath ?? folder.EffectivePath,
        location.Available,
        location.Message,
        location.ScopeLabel,
        location.Source.ToString(),
        location.Pending,
        reviewFolder);

    internal static ChapterNotePayload Note(DevbookAnnotation annotation) => new(
        annotation.Id,
        annotation.BlockIndex,
        annotation.Body,
        annotation.Author,
        annotation.CreatedAt,
        annotation.UpdatedAt,
        annotation.Resolved,
        DevbookAnnotationKinds.Name(annotation.Kind),
        annotation.Quote);
}
