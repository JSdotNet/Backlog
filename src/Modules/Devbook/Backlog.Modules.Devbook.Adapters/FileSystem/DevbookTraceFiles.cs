using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// Reads a <c>trace.json</c> an evidence source put on disk, and the <c>manifest.json</c>
/// beside it, for the proof marks and Proof folds the Devbook viewer draws: the file opened here, beside the other evidence readers, so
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

    /// <summary>The evidence manifest in the file, or null when the file is not there
    /// or is not a manifest <see cref="DevbookEvidenceManifest.Parse"/> understands.</summary>
    public static async Task<DevbookEvidenceManifest?> ReadManifestAsync(string fullPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fullPath);

        if (!File.Exists(fullPath)) return null;

        return DevbookEvidenceManifest.Parse(await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false));
    }
}
