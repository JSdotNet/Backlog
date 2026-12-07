using System.Text.RegularExpressions;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// The frames a stage's screenshots resolve to once its evidence was published — read
/// from the repository's evidence ref rather than the run's worktree, so a finished run
/// keeps its pictures after the worktree is removed.
/// <para>
/// A stage names the manifest devbook's <c>publish-evidence</c> procedure wrote, as one
/// of its scenario evidence paths or one of its links (<see cref="DeliveryEvidenceManifestRef"/>).
/// A stage that names none reads as it always did: its screenshots are file names
/// relative to the worktree. Notification images are not this port's: the notify
/// procedure picks them from the local capture before the worktree goes.
/// </para>
/// </summary>
public interface IDeliveryRunEvidence
{
    /// <summary>
    /// The frames the stage at <paramref name="stageIndex"/> resolves through its
    /// published manifest, or null where it names none, the manifest is not on the
    /// repository's evidence ref, or the repository has no evidence ref at all.
    /// </summary>
    Task<DeliveryStageFrames?> FramesAsync(DeliveryRun run, int stageIndex, CancellationToken cancellationToken = default);
}

/// <summary>
/// One stage's screenshots as read from the evidence ref: each screenshot path the stage
/// sent, as sent, mapped to the picture as a <c>data:</c> URI. A path the manifest does
/// not list, or whose file the ref does not hold, is not in the map.
/// </summary>
/// <param name="Ref">The evidence ref the frames were read from.</param>
/// <param name="Commit">The evidence commit the frames were read at.</param>
/// <param name="Images">Each resolved screenshot path, as the stage sent it, to its picture.</param>
public sealed record DeliveryStageFrames(string Ref, string Commit, IReadOnlyDictionary<string, string> Images)
{
    /// <summary>The evidence commit as a source line names it.</summary>
    public string ShortCommit => Commit.Length > 7 ? Commit[..7] : Commit;
}

/// <summary>
/// Where a published evidence manifest sits, as a stage named it — in one of two
/// spellings, both ending in <c>manifest.json</c>:
/// <list type="bullet">
/// <item><description><c>&lt;ref&gt;:&lt;path&gt;</c>, git's own way of naming a file on
/// a ref — <c>evidence/main:3f9c2e1/manifest.json</c>;</description></item>
/// <item><description>the file's github.com address —
/// <c>https://github.com/&lt;owner&gt;/&lt;repo&gt;/blob/&lt;ref or commit&gt;/&lt;path&gt;</c>,
/// which also names the repository.</description></item>
/// </list>
/// <para>
/// A ref may itself hold slashes, so a github.com address cannot say where its ref
/// ends; <see cref="Location"/> keeps ref and path together and the reader splits it
/// against the evidence ref it knows. Anything else — a worktree path to a manifest
/// nobody published — is not a reference, and the stage reads as it did.
/// </para>
/// </summary>
/// <param name="Repository">The repository as <c>owner/name</c>, where the address names one.</param>
/// <param name="Location">The ref or commit, a slash, then the manifest's path on it.</param>
public sealed partial record DeliveryEvidenceManifestRef(string? Repository, string Location)
{
    /// <summary>The manifest's file name.</summary>
    public const string FileName = "manifest.json";

    /// <summary>The reference a text spells, or null when it spells none.</summary>
    public static DeliveryEvidenceManifestRef? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var trimmed = text.Trim();

        if (GitHubBlob().Match(trimmed) is { Success: true } blob)
        {
            return new DeliveryEvidenceManifestRef($"{blob.Groups["owner"].Value}/{blob.Groups["repo"].Value}", blob.Groups["location"].Value);
        }

        if (RefPath().Match(trimmed) is { Success: true } named)
        {
            return new DeliveryEvidenceManifestRef(null, $"{named.Groups["ref"].Value}/{named.Groups["path"].Value}");
        }

        return null;
    }

    /// <summary>
    /// The manifest a stage names: the first of its scenarios' evidence paths, then of
    /// its links, that is a reference. Null for a stage that names none.
    /// </summary>
    public static DeliveryEvidenceManifestRef? Of(DeliveryRunStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        foreach (var scenario in stage.Scenarios)
        {
            foreach (var path in scenario.Evidence ?? [])
            {
                if (Parse(path) is { } named) return named;
            }
        }

        foreach (var link in stage.Links)
        {
            if (Parse(link.Url) is { } named) return named;
        }

        return null;
    }

    /// <summary>The path on the evidence ref, where <see cref="Location"/> starts with
    /// <paramref name="refOrCommit"/>; null where it names another ref.</summary>
    public string? PathOn(string refOrCommit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refOrCommit);

        var prefix = refOrCommit.Trim('/') + "/";
        return Location.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Location.Length > prefix.Length
            ? Location[prefix.Length..]
            : null;
    }

    [GeneratedRegex(@"^https://github\.com/(?<owner>[\w.-]+)/(?<repo>[\w.-]+)/(?:blob|raw)/(?<location>[^?#\s]+/manifest\.json)(?:[?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubBlob();

    // The ref has no colon and no backslash and does not start with a drive letter's
    // shape — "C:" is a Windows path, never a ref — and the path starts with no slash,
    // so any other address ("https://…") is no reference either.
    [GeneratedRegex(@"^(?<ref>[A-Za-z0-9._-][A-Za-z0-9._/-]+):(?<path>(?:[^:/\\\s][^:\\\s]*/)?manifest\.json)$", RegexOptions.IgnoreCase)]
    private static partial Regex RefPath();
}
