using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// Reads a <c>trace.json</c> an evidence source put on disk, for the proof marks the
/// Devbook viewer draws: the file opened here, beside the other evidence readers, so
/// the screen that draws the marks asks rather than opening files itself.
/// </summary>
public static class DevbookTraceFiles
{
    /// <summary>The table in the file, or null when the file is not there or is not a
    /// table <see cref="DevbookTraceTable.Parse"/> understands.</summary>
    public static async Task<DevbookTraceTable?> ReadAsync(string fullPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fullPath);

        if (!File.Exists(fullPath)) return null;

        return DevbookTraceTable.Parse(await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false));
    }
}
