using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The screen's half of <see cref="DevbookSyncReading"/>: the one member that builds a UI type,
/// kept here so the reading in Backlog.Modules.Devbook names no component library type.
/// </summary>
public static class DevbookSyncReadingScopes
{
    /// <summary>
    /// The scope a pane cascades over the open document: the reading answers what each
    /// record asks, and <paramref name="write"/>, null where no direction may be set, is
    /// handed the block's item path (the document path, or <c>path#slug</c>) with the
    /// direction or null to inherit. Only the file's own block offers a picker; a chapter's
    /// own direction is shown read-only.
    /// </summary>
    public static DevbookSyncScope Scope(this DevbookSyncReading reading, string documentPath, Func<string, string?, Task>? write)
    {
        ArgumentNullException.ThrowIfNull(reading);

        return new(
            (level, heading) =>
                reading.Describe(level, heading) is { } state && (state.Stated is not null || reading.IsFileBlock(level, heading))
                    ? state
                    : null,
            write is null
                ? null
                : (level, heading, direction) => write(reading.ItemPath(documentPath, level, heading), direction),
            reading.IsFileBlock);
    }
}
