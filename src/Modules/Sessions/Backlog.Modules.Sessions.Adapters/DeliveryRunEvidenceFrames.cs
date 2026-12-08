using System.Text.Json;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// Resolves a stage's screenshots through the evidence manifest it names, on the
/// repository's evidence ref, read through the Devbook folder source that already
/// fetches that ref for the Devbook viewer (<see cref="IDevbookFolderSource.PrepareEvidenceAsync"/>);
/// a branch's published runs are read from that branch's own ref,
/// <c>evidence/&lt;branch-slug&gt;</c> (<see cref="IDevbookFolderSource.PrepareBranchEvidenceAsync"/>).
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

    public async Task<DeliveryBranchEvidence?> BranchEvidenceAsync(string repository, string branch, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        if (await PublishedAsync(repository, branch, cancellationToken).ConfigureAwait(false) is not { } published) return null;

        return new DeliveryBranchEvidence(published.Evidence.Ref, published.Evidence.Commit, published.Manifests);
    }

    public async Task<DeliveryBranchFrames?> BranchFramesAsync(string repository, string branch, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        if (_folders is null || await PublishedAsync(repository, branch, cancellationToken).ConfigureAwait(false) is not { } published) return null;

        var (evidence, manifests) = published;
        var files = manifests
            .Select(path => (Path: path, Full: Path.GetFullPath(Path.Combine(evidence.RootPath, path.Replace('/', Path.DirectorySeparatorChar)))))
            .Where(manifest => evidence.Relative(manifest.Full) is not null)
            .ToList();
        if (files.Count == 0) return null;

        await _folders.PrepareEvidenceFilesAsync(evidence, [.. files.Select(manifest => manifest.Full)], cancellationToken).ConfigureAwait(false);

        // The latest run the branch published: a manifest that names another branch —
        // two branches can share a slug, so an evidence ref — is not this one's.
        (string Path, string Full, BranchManifest Manifest)? latest = null;
        foreach (var (path, full) in files)
        {
            if (await ReadTextAsync(full, cancellationToken).ConfigureAwait(false) is not { } text) continue;
            if (BranchManifest.Parse(text) is not { } manifest) continue;
            if (manifest.Branch is { } named && !string.Equals(named, branch, StringComparison.OrdinalIgnoreCase)) continue;

            if (latest is null || (manifest.RanAt ?? DateTimeOffset.MinValue) > (latest.Value.Manifest.RanAt ?? DateTimeOffset.MinValue))
            {
                latest = (path, full, manifest);
            }
        }

        if (latest is not { } chosen) return null;

        var folder = Path.GetDirectoryName(chosen.Full)!;
        var pictures = chosen.Manifest.Items
            .Where(item => IsImage(item.Path))
            .Select(item => (Item: item, Full: Path.GetFullPath(Path.Combine(folder, item.Path.Replace('/', Path.DirectorySeparatorChar)))))
            .Where(picture => evidence.Relative(picture.Full) is { } relative && Holds(evidence, relative))
            .OrderByDescending(picture => string.Equals(picture.Item.Outcome, "failed", StringComparison.OrdinalIgnoreCase))
            .Take(DeliveryBranchFrames.MaxFrames)
            .ToList();

        if (pictures.Count > 0)
        {
            await _folders.PrepareEvidenceFilesAsync(evidence, [.. pictures.Select(picture => picture.Full).Distinct(StringComparer.OrdinalIgnoreCase)], cancellationToken).ConfigureAwait(false);
        }

        var frames = new List<DeliveryEvidenceFrame>();
        foreach (var (item, full) in pictures)
        {
            if (await ReadImageAsync(full, cancellationToken).ConfigureAwait(false) is { } image)
            {
                frames.Add(new DeliveryEvidenceFrame(item.Path, item.Claim, item.Role, item.Outcome, image));
            }
        }

        return new DeliveryBranchFrames(evidence.Ref, evidence.Commit, chosen.Path, chosen.Manifest.RanAt, frames);
    }

    /// <summary>
    /// The branch's evidence ref and the manifests on it: the first of
    /// <see cref="BranchEvidenceRefs"/> that holds any. Null where none does, so a
    /// repository whose evidence source is off, or a branch that never published, has none.
    /// </summary>
    private async Task<(DevbookEvidence Evidence, IReadOnlyList<string> Manifests)?> PublishedAsync(string repository, string branch, CancellationToken cancellationToken)
    {
        if (_folders is null) return null;

        foreach (var evidenceRef in BranchEvidenceRefs(branch))
        {
            var evidence = await _folders.PrepareBranchEvidenceAsync(repository, evidenceRef, cancellationToken).ConfigureAwait(false);
            if (evidence is null) continue;

            var manifests = BranchManifests(evidence);
            if (manifests.Count > 0) return (evidence, manifests);
        }

        return null;
    }

    /// <summary>
    /// The manifests a branch's evidence ref holds: <c>&lt;short-sha&gt;/manifest.json</c>
    /// at its root, one per published run, ref-relative and <c>/</c>-separated.
    /// </summary>
    internal static IReadOnlyList<string> BranchManifests(DevbookEvidence evidence) =>
    [
        .. evidence.Files
            .Select(Normalize)
            .Where(path => path.Split('/') is [{ Length: > 0 }, var file]
                && string.Equals(file, DeliveryEvidenceManifestRef.FileName, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>
    /// The refs a branch's evidence may be published to, <c>evidence/&lt;slug&gt;</c>. The
    /// slug <c>publish-evidence</c> and <c>evidence.yml</c> write comes first: the branch
    /// lower-cased, every run of characters other than <c>a-z0-9</c> one dash. A recipe
    /// that only turned the slashes into dashes is read second, where that differs other
    /// than in case: a ref's snapshot, its fetch memory and its folder on a Windows disk
    /// are all keyed without case, so two refs that differ only in case cannot be read
    /// apart here, and the canonical one is the one devbook writes.
    /// </summary>
    internal static IReadOnlyList<string> BranchEvidenceRefs(string branch)
    {
        ArgumentNullException.ThrowIfNull(branch);

        var trimmed = branch.Trim();
        var canonical = System.Text.RegularExpressions.Regex.Replace(trimmed.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        var dashed = trimmed.Replace('/', '-').Trim('-');

        return
        [
            .. new[] { canonical, dashed }
                .Where(slug => slug.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(slug => $"{EvidenceRefPrefix}{slug}")
        ];
    }

    private const string EvidenceRefPrefix = "evidence/";

    private static async Task<string?> ReadTextAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(file) ? await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What a branch's frames read off a manifest: the branch it names, when it
    /// ran, and its items.</summary>
    private sealed record BranchManifest(string? Branch, DateTimeOffset? RanAt, IReadOnlyList<BranchItem> Items)
    {
        public static BranchManifest? Parse(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.ValueKind is not JsonValueKind.Object) return null;

                var ranAt = Text(root, "ranAt") is { } at && DateTimeOffset.TryParse(at, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : (DateTimeOffset?)null;
                var items = root.TryGetProperty("items", out var list) && list.ValueKind is JsonValueKind.Array
                    ? list.EnumerateArray()
                        .Where(item => item.ValueKind is JsonValueKind.Object && !string.IsNullOrWhiteSpace(Text(item, "path")))
                        .Select(item => new BranchItem(Text(item, "path")!, Text(item, "claim"), Text(item, "role"), Text(item, "outcome")))
                        .ToList()
                    : [];

                return new BranchManifest(Text(root, "branch") is { Length: > 0 } named ? named : null, ranAt, items);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private sealed record BranchItem(string Path, string? Claim, string? Role, string? Outcome);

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
