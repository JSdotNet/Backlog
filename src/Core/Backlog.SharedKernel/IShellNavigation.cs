namespace Backlog.SharedKernel;

/// <summary>
/// Where the desktop shell's workspace was left, kept per device in the shell's own navigation file
/// (local ADR 0098 §4, local ADR 0085 §5 and §9): the surface and main view it reopens on, the
/// header's repository scope and the Lobes atlas's place. The shell reads and writes it through this
/// port; <c>Backlog.Infrastructure.FileSystem</c>'s navigation store answers it, and the composition
/// root registers it. A module's own choices kept in the same file go through that module's port.
/// </summary>
public interface IShellNavigation
{
    /// <summary>The surface last set, or null while nothing has been remembered.</summary>
    string? LastSurface { get; }

    /// <summary>The main view the workspace was showing, by its surface id.</summary>
    string LastView { get; }

    /// <summary>The header's repository scope, by alias, the anchor first; empty for All.</summary>
    IReadOnlyList<string> RepositoryScope { get; }

    /// <summary>The surface the Lobes atlas returns to, or null.</summary>
    string? AtlasReturnSurface { get; }

    /// <summary>The scope the Lobes atlas was opened on, or null for All.</summary>
    string? AtlasScope { get; }

    /// <summary>Remembers the surface on screen.</summary>
    void SetLastSurface(string? surface);

    /// <summary>Remembers the main view, by its surface id.</summary>
    void SetLastView(string view);

    /// <summary>Remembers the header's repository scope, in the order given.</summary>
    void SetRepositoryScope(IReadOnlyList<string> aliases);

    /// <summary>Replaces the atlas's place — its way back and its scope — in one save.</summary>
    void SetAtlasPlace(string? returnSurface, string? scope);
}
