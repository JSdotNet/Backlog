namespace Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;

/// <summary>
/// How a panel's chapter comes off disk: <see cref="File.ReadAllTextAsync(string, CancellationToken)"/>.
/// A test seam only: a subclass lets a test make an older read finish last; no host
/// registers one, so a panel falls back to <see cref="Disk"/>.
/// </summary>
internal class DevbookChapterFileReader
{
    internal static DevbookChapterFileReader Disk { get; } = new();

    internal virtual Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) =>
        File.ReadAllTextAsync(path, cancellationToken);
}
