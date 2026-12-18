using Backlog.Modules.Devbook.Abstractions;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// What a panel hands the editing surface: the chapter, and the chapter as it is
/// on disk right now, read per selection.
/// <para>A read that fails takes the ref down with it: a ref with no text would open an
/// editor on an empty buffer whose first debounce writes that emptiness over the file.</para>
/// <para>Public, with <see cref="LoadAsync(IServiceProvider, string, string?, string?, bool, CancellationToken)"/>,
/// so another context's panel loads a file through it (local ADR 0040 §2).</para>
/// </summary>
public sealed record DevbookChapterContent(DevbookChapterRef? Chapter, string? Text)
{
    /// <summary>Nothing selected, or nothing editable about what is. Panels hold
    /// this rather than two nullable fields so the pair cannot drift apart.</summary>
    public static DevbookChapterContent None { get; } = new(null, null);

    /// <summary>Loads against a folder the devbook-folder port located.</summary>
    /// <param name="reader">The disk when omitted; see <see cref="DevbookChapterFileReader"/>.</param>
    internal static Task<DevbookChapterContent> LoadAsync(
        string areaKey,
        DevbookFolderLocation? location,
        string? selection,
        CancellationToken cancellationToken = default,
        DevbookChapterFileReader? reader = null) =>
        LoadAsync(DevbookChapterResolver.TryResolve(areaKey, location, selection), reader, cancellationToken);

    /// <summary>Loads against a root a store already holds.
    /// <para>
    /// <paramref name="canEdit"/> is the store's answer to whether that root may be
    /// written to, and a caller that holds a read model holds it. Left to default
    /// here, a chapter read out of a branch snapshot arrived marked editable —
    /// the store had said read-only, the status control was hidden on that word,
    /// and the edit control beside it was offered anyway.
    /// </para></summary>
    /// <param name="reader">The disk when omitted; see <see cref="DevbookChapterFileReader"/>.</param>
    internal static Task<DevbookChapterContent> LoadAsync(
        string areaKey,
        string? rootPath,
        string? selection,
        bool canEdit = true,
        CancellationToken cancellationToken = default,
        DevbookChapterFileReader? reader = null) =>
        LoadAsync(DevbookChapterResolver.TryResolve(areaKey, rootPath, selection, canEdit: canEdit), reader, cancellationToken);

    /// <summary>Loads against a root, reading the file through the host's chapter
    /// reader when it composes one and the disk when it does not — the lookup
    /// every panel here does once, done for a caller that cannot see the reader.</summary>
    public static Task<DevbookChapterContent> LoadAsync(
        IServiceProvider services,
        string areaKey,
        string? rootPath,
        string? selection,
        bool canEdit = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        return LoadAsync(areaKey, rootPath, selection, canEdit, cancellationToken, services.GetService<DevbookChapterFileReader>() ?? DevbookChapterFileReader.Disk);
    }

    private static async Task<DevbookChapterContent> LoadAsync(DevbookChapterRef? chapter, DevbookChapterFileReader? reader, CancellationToken cancellationToken)
    {
        if (chapter is null) return None;

        try
        {
            return new DevbookChapterContent(chapter, await (reader ?? DevbookChapterFileReader.Disk).ReadAllTextAsync(chapter.FullPath, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A chapter the panel can list and cannot read is a chapter nobody
            // should be invited to edit. The panel keeps rendering whatever it
            // parsed before the file became unreadable, which is the habit every
            // one of these panels already has.
            return None;
        }
    }
}
