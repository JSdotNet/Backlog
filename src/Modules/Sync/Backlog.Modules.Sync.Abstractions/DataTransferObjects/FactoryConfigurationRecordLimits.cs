namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// What a <see cref="FactoryConfigurationChange"/> must be for the service to store it, and
/// <see cref="WhyRefused"/>, the one rule both ends run — shared on
/// <see cref="DevbookSubjectRecordLimits"/>'s precedent, so a change the desktop thinks fits
/// never refuses every batch it is in.
/// <para>
/// The bounds keep one repository's record under Cosmos's document limit: at most
/// <see cref="MaxVersions"/> versions of at most <see cref="ConfigurationLength"/> encoded
/// bytes each. The Factory's store keeps no more versions than that, dropping the oldest, and refuses
/// a longer configuration before it saves one.
/// </para>
/// <para>
/// The autonomy record shares the container and these bounds: it travels as exactly one
/// version, never a revert, whose text is the record as JSON. The service reads no further
/// into it than into a configuration (local ADR 0081 §1).
/// </para>
/// </summary>
public static class FactoryConfigurationRecordLimits
{
    /// <summary>The record kind of the lanes. Still a kind this rule reads, so a desktop that
    /// predates the move to <c>.devbook/factory.json</c> is not refused its whole batch; the
    /// push drops it (<see cref="FactoryRecordKinds"/>).</summary>
    public const string ConfigurationKind = FactoryRecordKinds.Configuration;

    /// <summary>The record kind of the autonomy record: one version, the record as JSON.</summary>
    public const string AutonomyKind = FactoryRecordKinds.Autonomy;

    /// <summary>The longest repository alias, as for a remark.</summary>
    public const int RepositoryAliasLength = AnnotationRecordLimits.RepositoryAliasLength;

    /// <summary>The longest <c>by</c> label, as a remark's author.</summary>
    public const int ByLength = AnnotationRecordLimits.AuthorLength;

    /// <summary>The largest configuration, in UTF-8 bytes once written as a JSON string — the
    /// form a replica document stores it in, every quote and non-ASCII character escaped — so
    /// <see cref="MaxVersions"/> of them stay well under Cosmos's 2 MB document limit.</summary>
    public const int ConfigurationLength = 32_768;

    /// <summary>The size <paramref name="configuration"/> counts against
    /// <see cref="ConfigurationLength"/>: its UTF-8 bytes once encoded as a JSON string.</summary>
    public static int EncodedLength(string configuration) =>
        System.Text.Json.JsonEncodedText.Encode(configuration).EncodedUtf8Bytes.Length;

    /// <summary>The most versions one record carries.</summary>
    public const int MaxVersions = 40;

    /// <summary>The record kinds the wire knows.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [ConfigurationKind, AutonomyKind];

    /// <summary>
    /// Why the service would refuse <paramref name="change"/>, or null when it would store it.
    /// A reason names the field and never repeats the caller's value.
    /// </summary>
    public static string? WhyRefused(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        // Null only when a caller's JSON left it out; the type says otherwise.
        if (change.Configuration is null)
        {
            return "A factory configuration change needs the record it changes.";
        }

        if (change.Id == Guid.Empty)
        {
            return "A factory configuration change needs the id of the record it changes.";
        }

        var record = change.Configuration;

        if (string.IsNullOrWhiteSpace(record.RepositoryAlias))
        {
            return "A factory configuration needs the alias of its repository.";
        }

        if (!Kinds.Contains(record.Kind, StringComparer.Ordinal))
        {
            return "A factory record's kind is configuration or autonomy, spelled in lower case.";
        }

        if (record.Versions is null || record.Versions.Count == 0)
        {
            return "A factory configuration carries at least one valid version.";
        }

        if (record.Versions.Count > MaxVersions)
        {
            return $"A factory configuration carries at most {MaxVersions} versions; this one carried {record.Versions.Count}.";
        }

        if (record.Kind == AutonomyKind && (record.Versions.Count != 1 || record.Versions[0]?.RevertedFrom is not null))
        {
            return "An autonomy record travels as one version, never a revert.";
        }

        var previous = 0;
        foreach (var version in record.Versions)
        {
            if (version is null)
            {
                return "A factory configuration's versions may not be empty.";
            }

            if (version.Version <= previous)
            {
                return "A factory configuration's versions are numbered from 1 and rise, oldest first.";
            }

            previous = version.Version;

            if (string.IsNullOrWhiteSpace(version.Configuration))
            {
                return "A factory configuration version needs its configuration.";
            }

            if (EncodedLength(version.Configuration) > ConfigurationLength)
            {
                return $"A factory configuration may be at most {ConfigurationLength} bytes once encoded; one version was {EncodedLength(version.Configuration)}.";
            }

            if (string.IsNullOrWhiteSpace(version.By))
            {
                return "A factory configuration version needs who saved it.";
            }

            if (version.By.Length > ByLength)
            {
                return $"A factory configuration version's by may be at most {ByLength} characters; one was {version.By.Length}.";
            }

            if (version.RevertedFrom is { } from && (from < 1 || from >= version.Version))
            {
                return "A revert restores an earlier version.";
            }
        }

        return record.RepositoryAlias.Length > RepositoryAliasLength
            ? $"A factory configuration's repository alias may be at most {RepositoryAliasLength} characters; this one was {record.RepositoryAlias.Length}."
            : null;
    }
}
