using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.Services;

/// <summary>
/// The Factory's configuration use case (local ADR 0081 as amended): a repository's
/// configuration is its committed <c>.devbook/factory.json</c>, read through
/// <see cref="IFactoryConfigurationFiles"/> — the clone first, then the default branch. A
/// repository that commits none follows the built-in order, which the map draws from devbook's
/// default lanes.
/// <para>
/// An edit is checked against every refusal of the factory contract. One that trips a refusal is
/// the draft on this device and is never proposed. One that passes and differs from the file
/// waits as a draft until a pull request carries it. One the file already holds clears the draft.
/// Who saved a draft is the caller's label; when is this class's clock.
/// </para>
/// </summary>
public sealed class FactoryConfigurations : IFactoryConfigurations
{
    /// <summary>The largest configuration a draft keeps, in UTF-8 bytes once written as a JSON
    /// string.</summary>
    public const int MaxConfigurationLength = 32_768;

    /// <summary>Why a passing edit stays a draft on a host that cannot open a pull
    /// request.</summary>
    internal const string NoProposalProblem =
        "Backlog cannot open a pull request for this repository, so the edit is kept on this device as a draft.";

    private readonly IFactoryLocalStore _store;
    private readonly IFactoryConfigurationFiles _files;
    private readonly TimeProvider _time;

    public FactoryConfigurations(IFactoryLocalStore store, IFactoryConfigurationFiles files, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(files);

        _store = store;
        _files = files;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        var file = await _files.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);

        // A source that could not answer keeps the last file one did: the autonomy policy is read
        // from it between reads, and an outage must not reset it to the defaults.
        var state = file.Source == FactoryConfigurationSource.Unreadable
            ? _store.Read(repositoryAlias)
            : _store.Update(repositoryAlias, held => held?.LastRead == file ? null : (held ?? Empty(repositoryAlias)) with { LastRead = file });

        return Compose(repositoryAlias, file, state);
    }

    /// <inheritdoc />
    public async Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        if (JsonEncodedText.Encode(configuration).EncodedUtf8Bytes.Length > MaxConfigurationLength)
        {
            var held = _store.Read(repositoryAlias);
            return new FactorySaveResult(FactorySaveOutcome.TooLarge, Compose(repositoryAlias, held?.LastRead ?? FactoryFileRead.Unreadable, held), []);
        }

        var refusals = FactoryChecker.Check(configuration);
        if (refusals.Count > 0)
        {
            var drafted = Draft(repositoryAlias, new FactoryConfigurationDraft(configuration, refusals, by, _time.GetUtcNow()));
            return new FactorySaveResult(FactorySaveOutcome.Draft, Compose(repositoryAlias, drafted.LastRead ?? FactoryFileRead.Unreadable, drafted), refusals);
        }

        var file = _store.Read(repositoryAlias)?.LastRead ?? await _files.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        if (SameConfiguration(Drawn(file), configuration))
        {
            var cleared = _store.Update(repositoryAlias, held => held?.Draft is null ? null : held with { Draft = null });
            return new FactorySaveResult(FactorySaveOutcome.Unchanged, Compose(repositoryAlias, file, cleared), []);
        }

        var kept = Draft(repositoryAlias, new FactoryConfigurationDraft(configuration, [], by, _time.GetUtcNow()));
        return new FactorySaveResult(FactorySaveOutcome.Unavailable, Compose(repositoryAlias, file, kept), [], NoProposalProblem);
    }

    private FactoryLocalState Draft(string repositoryAlias, FactoryConfigurationDraft draft) =>
        _store.Update(repositoryAlias, held => (held ?? Empty(repositoryAlias)) with { Draft = draft })!;

    private static FactoryLocalState Empty(string repositoryAlias) => new(repositoryAlias, null, null, null, null);

    /// <summary>The text the map draws for <paramref name="file"/>: its own, devbook's default
    /// lanes when the repository commits none, or null when nothing answered.</summary>
    private static string? Drawn(FactoryFileRead file) => file.Source switch
    {
        FactoryConfigurationSource.None => FactoryContractResources.DefaultLanes,
        FactoryConfigurationSource.Unreadable => null,
        _ => file.Text,
    };

    private static FactoryConfigurationRead Compose(string repositoryAlias, FactoryFileRead file, FactoryLocalState? state)
    {
        var configuration = Drawn(file);

        return new FactoryConfigurationRead(
            repositoryAlias,
            file.Source,
            configuration,
            file.Commit,
            file.Branch,
            configuration is null || file.Source == FactoryConfigurationSource.None ? [] : FactoryChecker.Check(configuration),
            state?.Draft,
            state?.Pending,
            state?.Export);
    }

    /// <summary>Whether two texts hold the same configuration, whatever their layout: the map
    /// writes its own, and the committed file keeps the author's.</summary>
    private static bool SameConfiguration(string? held, string edited)
    {
        if (held is null) return false;
        if (string.Equals(held, edited, StringComparison.Ordinal)) return true;

        try
        {
            return JsonNode.DeepEquals(JsonNode.Parse(held), JsonNode.Parse(edited));
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
