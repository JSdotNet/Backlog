using System.Reflection;

namespace Backlog.Modules.Sync.Api;

/// <summary>
/// Which build of the service is running, read once off the entry assembly.
/// <para>The commit is the <c>&lt;sha&gt;</c> of the <c>&lt;version&gt;+&lt;sha&gt;</c> the SDK writes into
/// <see cref="AssemblyInformationalVersionAttribute"/> when it builds from a git checkout. Without one
/// the commit is empty rather than invented: a made-up value could compare equal to the repository.</para>
/// </summary>
internal static class BuildInformation
{
    private static readonly string Informational =
        typeof(BuildInformation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? string.Empty;

    /// <summary>The version half: <c>1.0.0</c> out of <c>1.0.0+8315afc…</c>.</summary>
    public static string Version { get; } = VersionOf(Informational);

    /// <summary>The commit half — the full sha the build was cut from, or empty
    /// when it was not stamped.</summary>
    public static string Commit { get; } = CommitOf(Informational);

    /// <summary>The release number the deploy stamped (<c>0.1.123</c>), or null for a
    /// build no release stamped. Kept apart from <see cref="Version"/>: that is the
    /// compatibility number clients stop syncing above, and a release must never
    /// move it.</summary>
    public static string? Release { get; } =
        ReleaseOf(typeof(BuildInformation).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>());

    /// <summary>The <c>BacklogRelease</c> assembly metadata, which the project writes
    /// from the MSBuild property of that name; null when it is absent or blank.</summary>
    public static string? ReleaseOf(IEnumerable<AssemblyMetadataAttribute> metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        var value = metadata.FirstOrDefault(entry => entry.Key == ReleaseMetadataKey)?.Value?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>The metadata key, and the MSBuild property, that carry the release.</summary>
    public const string ReleaseMetadataKey = "BacklogRelease";

    public static string VersionOf(string informational)
    {
        var plus = informational.IndexOf('+', StringComparison.Ordinal);

        return (plus < 0 ? informational : informational[..plus]).Trim();
    }

    public static string CommitOf(string informational)
    {
        var plus = informational.IndexOf('+', StringComparison.Ordinal);

        return plus < 0 ? string.Empty : informational[(plus + 1)..].Trim();
    }
}
