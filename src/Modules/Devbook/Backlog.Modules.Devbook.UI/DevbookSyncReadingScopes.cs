using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The screen's half of <see cref="DevbookSyncReading"/>. The reading moved into
/// Backlog.Infrastructure.Devbook beside the heading helpers it is built on (issue
/// #738), and the one member that built a UI type stayed here, so the adapter names
/// no component library type and the panels' <c>sync.Scope(...)</c> calls read as
/// they did.
/// </summary>
public static class DevbookSyncReadingScopes
{
    /// <summary>
    /// The scope a pane cascades over the open document: the reading answers what
    /// each record asks, and <paramref name="write"/> — null where no direction may
    /// be set, an archived repository — is handed the item path of the block, the
    /// bare document path for its own block and <c>path#slug</c> for a chapter, with
    /// the direction or null to inherit. The pane turns the item path into the
    /// direction map's address.
    /// <para>A direction is set per file on screen: only the file's own block
    /// offers a picker, and a chapter inherits it and draws nothing. A chapter the
    /// map — or an earlier picker, the MCP server, an import — gave a direction of
    /// its own still shows it, read-only, since the sweeps still follow it.</para>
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
