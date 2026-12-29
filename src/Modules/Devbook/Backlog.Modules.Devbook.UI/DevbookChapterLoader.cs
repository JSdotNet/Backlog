using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>Loads chapters for a panel of another context, which cannot see the
/// <see cref="DevbookChapterFileReader"/> they are read through (local ADR 0092 §8).</summary>
/// <remarks>Holds the reader rather than the services: a panel can load as its window closes,
/// when the window's services are gone.</remarks>
public sealed class DevbookChapterLoader
{
    private readonly DevbookChapterFileReader _reader;

    private DevbookChapterLoader(DevbookChapterFileReader reader) => _reader = reader;

    /// <summary>The loader over the host's chapter reader, or the disk where it composed none.</summary>
    /// <param name="services">The window's services, asked here and never again.</param>
    public static DevbookChapterLoader For(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return new DevbookChapterLoader(services.GetService<DevbookChapterFileReader>() ?? DevbookChapterFileReader.Disk);
    }

    /// <summary>Loads the chapter <paramref name="selection"/> names under a root;
    /// <see cref="DevbookChapterContent.None"/> where it names none or the file cannot be read.</summary>
    /// <param name="areaKey">The devbook area the root is.</param>
    /// <param name="rootPath">The folder the chapter is in, or null for none.</param>
    /// <param name="selection">The chapter's path as the menu names it.</param>
    /// <param name="canEdit">Whether that root may be written to.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    public Task<DevbookChapterContent> LoadAsync(
        string areaKey,
        string? rootPath,
        string? selection,
        bool canEdit = true,
        CancellationToken cancellationToken = default) =>
        DevbookChapterContent.LoadAsync(areaKey, rootPath, selection, canEdit, cancellationToken, _reader);
}
