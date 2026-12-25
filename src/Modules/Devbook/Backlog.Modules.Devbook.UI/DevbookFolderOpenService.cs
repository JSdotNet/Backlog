using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

public sealed class DevbookFolderOpenService(IDevbookFolderSource source, IFolderEditorLauncher launcher)
{
    public async Task OpenAsync(string areaKey, string? nodePath, string? repositoryAlias = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var location = source.Resolve(FolderKey(areaKey), repositoryAlias);
        if (!location.Available || string.IsNullOrWhiteSpace(location.FullPath))
        {
            throw new DevbookFolderOpenException(location.Message ?? $"{AreaLabel(areaKey)} is unavailable.");
        }

        var folderPath = ResolveFolderPath(location.FullPath, areaKey, nodePath);
        if (!Directory.Exists(folderPath))
        {
            throw new DevbookFolderOpenException($"The devbook folder was not found at {folderPath}.");
        }

        await LaunchAsync(folderPath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the whole Brain folder, whichever tab is on screen: the Brain is one
    /// workspace with its rules at its root, so that is the folder worth an editor
    /// window, not the one area the menu happens to show.
    /// </summary>
    public async Task OpenBrainAsync(IDevbookPersonalSource brain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(brain);
        cancellationToken.ThrowIfCancellationRequested();

        var location = brain.Resolve(brain.FolderKey);
        if (!location.Available || string.IsNullOrWhiteSpace(location.FullPath))
        {
            throw new DevbookFolderOpenException(location.Message ?? "The Brain folder is not set.");
        }

        if (!Directory.Exists(location.FullPath))
        {
            throw new DevbookFolderOpenException($"The Brain folder was not found at {location.FullPath}.");
        }

        await LaunchAsync(location.FullPath, cancellationToken).ConfigureAwait(false);
    }

    private async Task LaunchAsync(string folderPath, CancellationToken cancellationToken)
    {
        try
        {
            await launcher.OpenFolderAsync(folderPath, cancellationToken).ConfigureAwait(false);
        }
        catch (FolderEditorLaunchException ex)
        {
            // The launcher is domain-neutral and lives in the file-system adapter,
            // so it fails in its own vocabulary. Everything a knowledge screen can
            // show the user arrives as one exception type, and the launcher's
            // message is already the sentence to show — so it is carried across
            // verbatim rather than restated, with the original kept as the cause.
            throw new DevbookFolderOpenException(ex.Message, ex);
        }
    }

    private static string ResolveFolderPath(string rootPath, string areaKey, string? nodePath)
    {
        if (string.IsNullOrWhiteSpace(nodePath) || IsAreaRoot(areaKey, nodePath))
        {
            return rootPath;
        }

        var relativePath = NormalizeNodePath(areaKey, nodePath);
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        if (!fullPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            && !fullPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new DevbookFolderOpenException("The selected devbook folder is outside the configured devbook root.");
        }

        if (Directory.Exists(fullPath))
        {
            return fullPath;
        }

        if (string.Equals(areaKey, "instructions", StringComparison.OrdinalIgnoreCase)
            && (string.Equals(relativePath, ".agent", StringComparison.OrdinalIgnoreCase)
                || relativePath.StartsWith(".agent/", StringComparison.OrdinalIgnoreCase)))
        {
            var fallbackRelativePath = string.Equals(relativePath, ".agent", StringComparison.OrdinalIgnoreCase)
                ? ".agents"
                : ".agents/" + relativePath[".agent/".Length..];
            var fallback = Path.GetFullPath(Path.Combine(rootPath, fallbackRelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (Directory.Exists(fallback))
            {
                return fallback;
            }
        }
        return fullPath;
    }

    private static bool IsAreaRoot(string areaKey, string nodePath) =>
        IsLegacyAreaRoot(areaKey, nodePath)
        || DevbookLayoutFolders(areaKey).Any(folder => string.Equals(NormalizeSlashes(nodePath), folder, StringComparison.OrdinalIgnoreCase))
        || string.Equals(NormalizeSlashes(nodePath), AreaFolderName(areaKey), StringComparison.OrdinalIgnoreCase);

    private static bool IsLegacyAreaRoot(string areaKey, string nodePath) => areaKey.ToLowerInvariant() switch
    {
        "domain" => string.Equals(nodePath, ".domain", StringComparison.OrdinalIgnoreCase),
        "arc42" => string.Equals(nodePath, ".arc42", StringComparison.OrdinalIgnoreCase),
        "tech" => string.Equals(nodePath, ".tech", StringComparison.OrdinalIgnoreCase),
        "design" => string.Equals(nodePath, ".design", StringComparison.OrdinalIgnoreCase),
        "ai" => string.Equals(nodePath, ".ai", StringComparison.OrdinalIgnoreCase),
        "instructions" => string.Equals(nodePath, "instructions", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    private static string NormalizeNodePath(string areaKey, string nodePath)
    {
        var normalized = NormalizeSlashes(nodePath);
        if (string.Equals(areaKey, "instructions", StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        // The same folder in the devbook layout, spelled from the repository root.
        foreach (var devbookFolder in DevbookLayoutFolders(areaKey))
        {
            if (DevbookChapterKey.StartsWithSegment(normalized, devbookFolder)) return normalized[(devbookFolder.Length + 1)..];
        }

        var folderPrefix = AreaFolderName(areaKey) + "/";
        return normalized.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase)
            ? normalized[folderPrefix.Length..]
            : normalized;
    }

    /// <summary>The area's folder under <c>.devbook/</c>, e.g. <c>.devbook/arc42</c>.</summary>
    private static IEnumerable<string> DevbookLayoutFolders(string areaKey) =>
        DevbookPaths.FolderSpellings(FolderKey(areaKey).TrimStart('.')).Select(name => $"{DevbookFolderSetting.DevbookRoot}/{name}");

    private static string FolderKey(string areaKey) => DevbookAreaCatalog.FolderKey(areaKey);

    /// <summary>
    /// The area's own folder name as a menu node spells it: <c>arc42</c> for a section,
    /// and the review path (<c>defaults</c>) for a review folder. A review folder's key
    /// (<c>review/defaults</c>) is no section the catalog knows, so <see cref="FolderKey"/>
    /// returns it unchanged — yet its root node carries the bare path, which must name
    /// the root the key already resolved to rather than a folder beneath it.
    /// </summary>
    private static string AreaFolderName(string areaKey) =>
        DevbookReviewFolders.TryParseKey(areaKey, out var reviewPath)
            ? NormalizeSlashes(reviewPath)
            : FolderKey(areaKey).TrimStart('.');

    private static string NormalizeSlashes(string path) => path.Replace('\\', '/').Trim('/');

    private static string AreaLabel(string areaKey) => areaKey.ToLowerInvariant() switch
    {
        "domain" => "Domain",
        "arc42" => "Architecture",
        "tech" => "Technology",
        "design" => "Design",
        "ai" => "AI",
        "instructions" => "Instructions",
        _ => areaKey
    };
}

/// <summary>
/// The one failure a knowledge screen has to handle: everything
/// <see cref="DevbookFolderOpenService"/> can go wrong on — an unconfigured
/// area, a folder that is not there, a path outside the devbook root, and the
/// editor launch itself — arrives as this, so the panes catch one type and show
/// its message.
/// </summary>
public sealed class DevbookFolderOpenException : Exception
{
    public DevbookFolderOpenException(string message) : base(message) { }

    public DevbookFolderOpenException(string message, Exception innerException) : base(message, innerException) { }
}
