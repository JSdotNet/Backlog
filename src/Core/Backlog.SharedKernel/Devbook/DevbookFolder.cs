namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// Which devbook folder a document belongs to. The folder is not decoration:
/// it decides which <c>status</c> vocabulary applies and which metadata fields
/// are meaningful, so a component that knows the folder can flag a typo that a
/// folder-blind one has to render as if it were fine.
/// </summary>
public enum DevbookFolder
{
    /// <summary>Not one of the devbook folders, or not known yet. Everything
    /// still renders — only the vocabulary-aware behaviour stands down.</summary>
    Unknown,
    Arc42,
    Domain,
    Backlog,
    Tech,
    Design,

    /// <summary>The AI adoption record — how the project develops <em>with</em> AI,
    /// stage by stage. It rates a way of working on the same ladder <see cref="Tech"/>
    /// rates a technology on, which is deliberate and is the one thing a reader
    /// has to know to read either.</summary>
    Ai
}

/// <summary>
/// Derives <see cref="DevbookFolder"/> from a reference path. The folder is
/// always the first segment of a repository-relative path (<c>.tech/shared.md</c>),
/// so nothing has to be told which folder it is looking at as long as it has the
/// path a reference already carries.
/// </summary>
public static class DevbookFolders
{
    /// <summary>
    /// Reads the folder out of a path's first segment. Case-insensitive, and
    /// tolerant of the leading <c>/</c> or <c>./</c> that a hand-authored
    /// reference sometimes picks up — those are the same path, and rejecting
    /// them would silently drop a folder that is plainly there.
    /// </summary>
    public static DevbookFolder FromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return DevbookFolder.Unknown;

        var trimmed = path.Trim().Replace('\\', '/');
        if (trimmed.StartsWith("./", StringComparison.Ordinal)) trimmed = trimmed[2..];
        trimmed = trimmed.TrimStart('/');

        // The devbook layout nests every folder under .devbook/ without its dot:
        // .devbook/domain/... is the same folder as .domain/..., and either
        // architecture folder name is .arc42/...
        trimmed = DevbookPaths.ConventionalPath(trimmed);

        // The retired backlog folder is not one the layout recognises, but it is still named.
        const string devbookRoot = DevbookPaths.DevbookRoot + "/";
        if (trimmed.StartsWith(devbookRoot, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "." + trimmed[devbookRoot.Length..];
        }

        var end = trimmed.IndexOf('/');
        var segment = end < 0 ? trimmed : trimmed[..end];

        return segment.ToLowerInvariant() switch
        {
            ".arc42" => DevbookFolder.Arc42,
            ".domain" => DevbookFolder.Domain,
            ".backlog" => DevbookFolder.Backlog,
            ".tech" => DevbookFolder.Tech,
            ".design" => DevbookFolder.Design,
            ".ai" => DevbookFolder.Ai,
            _ => DevbookFolder.Unknown
        };
    }
}
