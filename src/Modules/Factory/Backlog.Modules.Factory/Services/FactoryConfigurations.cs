using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.Services;

/// <summary>
/// The Factory's configuration use case (local ADR 0079 §1): auto-saved, versioned only when
/// valid. A save that passes every refusal of the factory contract is the next version; one
/// that trips a refusal stays a draft beside the last valid version, which runs keep starting
/// on. A revert restores an earlier version as the next one. A repository with no record is
/// seeded from devbook's default lanes the first time it is opened, stamped
/// <see cref="SeedUpdatedAt"/> so a seed never outranks a saved version from another device.
/// <para>
/// A record keeps at most <see cref="MaxVersions"/> versions — the bound the wire holds it to —
/// so the oldest drop out as new ones are saved. Who saved each one is the caller's label;
/// when is this class's clock.
/// </para>
/// </summary>
public sealed class FactoryConfigurations : IFactoryConfigurations
{
    /// <summary>The most versions a record keeps, as the replication wire bounds it.</summary>
    public const int MaxVersions = 40;

    /// <summary>The largest configuration a record keeps, in UTF-8 bytes once written as a JSON
    /// string, as the wire bounds it.</summary>
    public const int MaxConfigurationLength = 32_768;

    /// <summary>The longest repository alias the wire carries.</summary>
    public const int MaxRepositoryAliasLength = 200;

    /// <summary>The longest <c>by</c> label the wire carries.</summary>
    public const int MaxByLength = 255;

    /// <summary>When a seeded record was last changed: the floor, so that any version saved on
    /// any device wins over a seed, and a device that opens a repository before its first pull
    /// never replaces a configuration someone already saved.</summary>
    public static readonly DateTimeOffset SeedUpdatedAt = DateTimeOffset.UnixEpoch;

    private readonly IFactoryConfigurationStore _store;
    private readonly TimeProvider _time;

    public FactoryConfigurations(IFactoryConfigurationStore store, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public FactoryConfigurationRecord? Get(string repositoryAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        return _store.Read(repositoryAlias);
    }

    /// <inheritdoc />
    public FactoryConfigurationRecord Open(string repositoryAlias, string by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        return _store.Update(repositoryAlias, held => held is null ? Seeded(repositoryAlias, by, _time.GetUtcNow()) : null)
            ?? _store.Read(repositoryAlias)!;
    }

    /// <inheritdoc />
    public FactorySaveResult Save(string repositoryAlias, string configuration, string by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        if (System.Text.Json.JsonEncodedText.Encode(configuration).EncodedUtf8Bytes.Length > MaxConfigurationLength
            || repositoryAlias.Length > MaxRepositoryAliasLength
            || by.Length > MaxByLength)
        {
            return new FactorySaveResult(FactorySaveOutcome.TooLarge, _store.Read(repositoryAlias), []);
        }

        var refusals = FactoryChecker.Check(configuration);
        var outcome = FactorySaveOutcome.Versioned;

        var record = _store.Update(repositoryAlias, held =>
        {
            var now = _time.GetUtcNow();

            if (refusals.Count > 0)
            {
                outcome = FactorySaveOutcome.Draft;
                var draft = new FactoryConfigurationDraft(configuration, refusals, by, now);

                // A draft never moves UpdatedAt: it does not replicate. A repository whose very
                // first save is refused has no valid version yet, so it is seeded from the
                // default lanes beneath the draft, and runs start on those.
                return held is null
                    ? Seeded(repositoryAlias, by, now) with { Draft = draft }
                    : held with { Draft = draft };
            }

            if (held is not null && held.Live.Configuration == configuration)
            {
                outcome = FactorySaveOutcome.Unchanged;
                return held.Draft is null ? null : held with { Draft = null };
            }

            return Next(held, repositoryAlias, configuration, by, now, revertedFrom: null);
        }) ?? _store.Read(repositoryAlias);

        return new FactorySaveResult(outcome, record, refusals);
    }

    /// <inheritdoc />
    public FactorySaveResult Revert(string repositoryAlias, int version, string by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        if (repositoryAlias.Length > MaxRepositoryAliasLength || by.Length > MaxByLength)
        {
            return new FactorySaveResult(FactorySaveOutcome.TooLarge, _store.Read(repositoryAlias), []);
        }

        var outcome = FactorySaveOutcome.Versioned;
        IReadOnlyList<FactoryRefusal> refusals = [];

        var record = _store.Update(repositoryAlias, held =>
        {
            var restored = held?.Versions.FirstOrDefault(v => v.Number == version);
            if (held is null || restored is null)
            {
                outcome = FactorySaveOutcome.UnknownVersion;
                return null;
            }

            if (restored.Configuration == held.Live.Configuration)
            {
                outcome = FactorySaveOutcome.Unchanged;
                return held.Draft is null ? null : held with { Draft = null };
            }

            // A version passed the rules when it was saved; the contract may have grown a rule
            // since, so the one restored is checked again and kept as a draft if it now fails.
            var now = _time.GetUtcNow();
            refusals = FactoryChecker.Check(restored.Configuration);
            if (refusals.Count > 0)
            {
                outcome = FactorySaveOutcome.Draft;
                return held with { Draft = new FactoryConfigurationDraft(restored.Configuration, refusals, by, now) };
            }

            return Next(held, repositoryAlias, restored.Configuration, by, now, restored.Number);
        }) ?? _store.Read(repositoryAlias);

        return new FactorySaveResult(outcome, record, refusals);
    }

    private static FactoryConfigurationRecord Seeded(string repositoryAlias, string by, DateTimeOffset now) =>
        new(
            FactoryConfigurationIds.For(repositoryAlias),
            repositoryAlias,
            [new FactoryConfigurationVersion(1, FactoryContractResources.DefaultLanes, by, now)],
            Draft: null,
            SeedUpdatedAt);

    /// <summary>The record with one more version, the draft cleared, and the oldest versions
    /// dropped past <see cref="MaxVersions"/>.</summary>
    private static FactoryConfigurationRecord Next(
        FactoryConfigurationRecord? held,
        string repositoryAlias,
        string configuration,
        string by,
        DateTimeOffset now,
        int? revertedFrom)
    {
        var versions = held?.Versions ?? [];
        var number = versions.Count == 0 ? 1 : versions[^1].Number + 1;
        var next = versions.Append(new FactoryConfigurationVersion(number, configuration, by, now, revertedFrom)).ToList();
        if (next.Count > MaxVersions) next.RemoveRange(0, next.Count - MaxVersions);

        // UpdatedAt must rise strictly, or the replica refuses the push as a tie: two saves in
        // one clock tick still order.
        var updatedAt = held is not null && now <= held.UpdatedAt ? held.UpdatedAt.AddTicks(1) : now;

        return new FactoryConfigurationRecord(
            held?.Id ?? FactoryConfigurationIds.For(repositoryAlias),
            held?.RepositoryAlias ?? repositoryAlias,
            next,
            Draft: null,
            updatedAt);
    }
}
