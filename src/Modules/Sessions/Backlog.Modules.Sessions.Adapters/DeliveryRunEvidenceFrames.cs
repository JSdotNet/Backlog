using System.Text.Json;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// Resolves a stage's screenshots through the evidence manifest it names, on the
/// repository's evidence ref, read through the Devbook folder source that already
/// fetches that ref for the Devbook viewer (<see cref="IDevbookFolderSource.PrepareEvidenceAsync"/>).
/// <para>
/// The manifest is devbook's: <c>items</c>, each with a <c>path</c> relative to the
/// manifest's own folder, and optionally the <c>source</c> path the file was captured
/// at in the worktree. A screenshot the stage sent is matched to the item whose
/// <c>source</c> is that path; where no item says, to the one item whose file name is
/// the screenshot's — two items of one name match neither, rather than the wrong one.
/// </para>
/// <para>
/// Every miss is the stage as it was: no manifest named, a repository without the ref,
/// a manifest the ref does not hold, an item outside the evidence, a picture too large.
/// Nothing here is a failure the pane reports; the file names stay.
/// </para>
/// </summary>
internal sealed class DeliveryRunEvidenceFrames : IDeliveryRunEvidence
{
    /// <summary>The largest picture drawn, as the Devbook viewer's shots.</summary>
    internal const long MaxImageBytes = 8 * 1024 * 1024;

    private readonly IDevbookFolderSource? _folders;

    internal DeliveryRunEvidenceFrames(IDevbookFolderSource? folders) => _folders = folders;

    public async Task<DeliveryStageFrames?> FramesAsync(DeliveryRun run, int stageIndex, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (_folders is null || stageIndex < 0 || stageIndex >= run.Stages.Count) return null;

        var stage = run.Stages[stageIndex];
        if (DeliveryEvidenceManifestRef.Of(stage) is not { } named) return null;

        var evidence = await _folders.PrepareEvidenceAsync(named.Repository ?? run.Repository, cancellationToken).ConfigureAwait(false);
        if (evidence is null) return null;

        if ((named.PathOn(evidence.Ref) ?? named.PathOn(evidence.Commit)) is not { } manifestPath) return null;
        if (!Holds(evidence, manifestPath)) return null;

        var manifestFile = Path.GetFullPath(Path.Combine(evidence.RootPath, manifestPath.Replace('/', Path.DirectorySeparatorChar)));
        if (evidence.Relative(manifestFile) is null) return null;

        await _folders.PrepareEvidenceFilesAsync(evidence, [manifestFile], cancellationToken).ConfigureAwait(false);

        var items = await ItemsAsync(manifestFile, cancellationToken).ConfigureAwait(false);
        if (items.Count == 0) return null;

        var manifestFolder = Path.GetDirectoryName(manifestFile)!;
        var wanted = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var shot in Screenshots(stage))
        {
            if (Match(items, shot) is not { } item) continue;

            var full = Path.GetFullPath(Path.Combine(manifestFolder, item.Replace('/', Path.DirectorySeparatorChar)));
            if (evidence.Relative(full) is not { } relative || !Holds(evidence, relative)) continue;

            wanted[shot] = full;
        }

        if (wanted.Count > 0)
        {
            await _folders.PrepareEvidenceFilesAsync(evidence, [.. wanted.Values.Distinct(StringComparer.OrdinalIgnoreCase)], cancellationToken).ConfigureAwait(false);
        }

        var images = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (shot, full) in wanted)
        {
            if (await ReadImageAsync(full, cancellationToken).ConfigureAwait(false) is { } image) images[shot] = image;
        }

        return new DeliveryStageFrames(evidence.Ref, evidence.Commit, images);
    }

    /// <summary>The stage's screenshot paths, as sent, the manifest reference itself left out.</summary>
    internal static IEnumerable<string> Screenshots(DeliveryRunStage stage) =>
        stage.Scenarios
            .SelectMany(scenario => scenario.Evidence ?? [])
            .Where(path => DeliveryEvidenceManifestRef.Parse(path) is null && IsImage(path))
            .Distinct(StringComparer.Ordinal);

    /// <summary>
    /// The manifest item a screenshot was published as, by its <c>source</c>, then by a
    /// file name no other item shares; null for none. Items are (path, source).
    /// </summary>
    internal static string? Match(IReadOnlyList<(string Path, string? Source)> items, string shot)
    {
        var wanted = Normalize(shot);

        foreach (var (path, source) in items)
        {
            if (source is not null && string.Equals(Normalize(source), wanted, StringComparison.OrdinalIgnoreCase)) return path;
        }

        var name = FileName(wanted);
        var named = items.Where(item => string.Equals(FileName(Normalize(item.Path)), name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();

        return named.Count == 1 ? named[0].Path : null;
    }

    /// <summary>The items of a manifest's text: each with a <c>path</c>, and its
    /// <c>source</c> where it has one. Empty for text that is not a manifest.</summary>
    internal static IReadOnlyList<(string Path, string? Source)> Items(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind is not JsonValueKind.Object
                || !document.RootElement.TryGetProperty("items", out var items)
                || items.ValueKind is not JsonValueKind.Array)
            {
                return [];
            }

            return
            [
                .. items.EnumerateArray()
                    .Where(item => item.ValueKind is JsonValueKind.Object)
                    .Select(item => (Path: Text(item, "path"), Source: Text(item, "source")))
                    .Where(item => !string.IsNullOrWhiteSpace(item.Path))
                    .Select(item => (item.Path!, item.Source))
            ];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static async Task<IReadOnlyList<(string Path, string? Source)>> ItemsAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(file) ? Items(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false)) : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static async Task<string?> ReadImageAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > MaxImageBytes) return null;

            var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
            return $"data:{MediaType(file)};base64,{Convert.ToBase64String(bytes)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Holds(DevbookEvidence evidence, string relative)
    {
        var wanted = Normalize(relative);
        return evidence.Files.Any(file => string.Equals(Normalize(file), wanted, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool IsImage(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp";

    private static string MediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => "image/png"
    };

    private static string FileName(string normalized) => normalized[(normalized.LastIndexOf('/') + 1)..];

    private static string Normalize(string path)
    {
        var forward = path.Trim().Replace('\\', '/');
        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];
        return forward.Trim('/');
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
}
