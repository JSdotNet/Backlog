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
/// the draft on this device and is never proposed. One that passes and differs is proposed through
/// <see cref="IFactoryProposals"/>: a pull request from a new <c>factory/&lt;alias-slug&gt;-â€¦</c>
/// branch cut from the default branch's head, or,
/// while one is pending for the repository, another commit on its branch — one pending pull
/// request per repository. One no pull request could carry stays the draft, and the answer says
/// why. One the file — or the pending pull request — already holds clears the draft. Backlog
/// never writes the default branch, nor a branch a run uses.
/// </para>
/// <para>
/// The pending pull request's state is read on every read and save: once merged or closed it is
/// no longer pending, and a merged one takes the draft that equals what it merged along.
/// Who saved a draft is the caller's label; when is this class's clock.
/// </para>
/// </summary>
public sealed class FactoryConfigurations : IFactoryConfigurations, IDisposable
{
    /// <summary>The largest configuration a draft keeps, in UTF-8 bytes once written as a JSON
    /// string.</summary>
    public const int MaxConfigurationLength = 32_768;

    /// <summary>Why a passing edit stays a draft on a host that cannot open a pull
    /// request.</summary>
    internal const string NoProposalProblem =
        "Backlog cannot open a pull request for this repository, so the edit is kept on this device as a draft.";

    /// <summary>The pull request's title.</summary>
    internal const string ProposalTitle = "Update the factory configuration";

    private readonly IFactoryLocalStore _store;
    private readonly IFactoryConfigurationFiles _files;
    private readonly IFactoryProposals _proposals;
    private readonly TimeProvider _time;

    // One proposal at a time: two saves that both found no pending pull request would otherwise
    // open two.
    private readonly SemaphoreSlim _proposing = new(1, 1);

    /// <param name="store">What this device keeps beside the file.</param>
    /// <param name="files">Where the committed file is read from.</param>
    /// <param name="time">The clock.</param>
    /// <param name="proposals">How a passing edit is proposed; null proposes nothing, and every
    /// passing edit stays a draft.</param>
    public FactoryConfigurations(IFactoryLocalStore store, IFactoryConfigurationFiles files, TimeProvider? time = null, IFactoryProposals? proposals = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(files);

        _store = store;
        _files = files;
        _time = time ?? TimeProvider.System;
        _proposals = proposals ?? new UnavailableFactoryProposals();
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
        state = await SettlePendingAsync(repositoryAlias, state, cancellationToken).ConfigureAwait(false);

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

        // An edit the checker refuses never leaves this device: no branch, no commit, no pull
        // request.
        var refusals = FactoryChecker.Check(configuration);
        if (refusals.Count > 0)
        {
            var drafted = Draft(repositoryAlias, new FactoryConfigurationDraft(configuration, refusals, by, _time.GetUtcNow()));
            return new FactorySaveResult(FactorySaveOutcome.Draft, Compose(repositoryAlias, drafted.LastRead ?? FactoryFileRead.Unreadable, drafted), refusals);
        }

        await _proposing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ProposeAsync(repositoryAlias, configuration, by, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _proposing.Release();
        }
    }

    /// <summary>Proposes an edit that passed: unchanged against what the repository holds or
    /// proposes, else a commit onto the pending pull request, else a new one.</summary>
    private async Task<FactorySaveResult> ProposeAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken)
    {
        var state = await SettlePendingAsync(repositoryAlias, _store.Read(repositoryAlias), cancellationToken).ConfigureAwait(false);
        var file = state?.LastRead ?? await _files.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);

        // While a pull request is pending, the edit is weighed against what its branch holds: an
        // edit back to the committed file is a change to propose, not an unchanged one.
        var held = state?.Pending is { } waiting ? waiting.Configuration : Drawn(file);
        if (SameConfiguration(held, configuration))
        {
            var cleared = _store.Update(repositoryAlias, current => current?.Draft is null ? null : current with { Draft = null });
            return new FactorySaveResult(FactorySaveOutcome.Unchanged, Compose(repositoryAlias, file, cleared), []);
        }

        var message = $"Update {FactoryConfigurationFile.Path}\n\nEdited in Backlog's Factory map by {by}.";

        if (state?.Pending is { } pending)
        {
            var committed = await _proposals.CommitAsync(pending, configuration, message, cancellationToken).ConfigureAwait(false);
            if (committed is Error refused) return Kept(repositoryAlias, file, configuration, by, refused.Message);

            var onto = _store.Update(repositoryAlias, current =>
                (current ?? Empty(repositoryAlias)) with { Draft = null, Pending = (current?.Pending ?? pending) with { Configuration = configuration } });
            return new FactorySaveResult(FactorySaveOutcome.Committed, Compose(repositoryAlias, file, onto), []);
        }

        // A new branch per pull request, cut from the default branch's head: the branch of one
        // merged or closed before is never written on again.
        var now = _time.GetUtcNow();
        var branch = FactoryBranches.Fresh(repositoryAlias, now);
        var opened = await _proposals.OpenAsync(repositoryAlias, branch, configuration, message, ProposalTitle, Body(by), cancellationToken).ConfigureAwait(false);
        if (opened is not Ok<FactoryProposal> ok)
        {
            return Kept(repositoryAlias, file, configuration, by, opened is Error error ? error.Message : NoProposalProblem);
        }

        var proposal = ok.Value;

        var proposed = _store.Update(repositoryAlias, current => (current ?? Empty(repositoryAlias)) with
        {
            Draft = null,
            Pending = new FactoryPendingPullRequest(proposal.Repository, proposal.Number, proposal.Url, branch, now, configuration),
        });
        return new FactorySaveResult(FactorySaveOutcome.Proposed, Compose(repositoryAlias, file, proposed), []);
    }

    /// <summary>A passing edit no pull request could carry: kept as the draft, and why
    /// said.</summary>
    private FactorySaveResult Kept(string repositoryAlias, FactoryFileRead file, string configuration, string by, string problem)
    {
        var kept = Draft(repositoryAlias, new FactoryConfigurationDraft(configuration, [], by, _time.GetUtcNow()));
        return new FactorySaveResult(FactorySaveOutcome.Unavailable, Compose(repositoryAlias, file, kept), [], problem);
    }

    /// <summary>
    /// <paramref name="state"/> with its pending pull request's state read again: one merged or
    /// closed is no longer pending — a merged one takes along the draft that equals what it
    /// merged — and one GitHub did not answer for stays pending.
    /// </summary>
    private async Task<FactoryLocalState?> SettlePendingAsync(string repositoryAlias, FactoryLocalState? state, CancellationToken cancellationToken)
    {
        if (state?.Pending is not { } pending) return state;

        var read = await _proposals.ReadStateAsync(pending, cancellationToken).ConfigureAwait(false);
        if (read == pending.State && read is not (FactoryPendingState.Merged or FactoryPendingState.Closed)) return state;

        return _store.Update(repositoryAlias, current =>
        {
            // Another save replaced the pull request meanwhile: it is not this one's to settle.
            if (current?.Pending is not { } held || held.Number != pending.Number || held.Repository != pending.Repository) return null;

            return read switch
            {
                FactoryPendingState.Merged => current with
                {
                    Pending = null,
                    Draft = current.Draft is { } draft && SameConfiguration(held.Configuration, draft.Configuration) ? null : current.Draft,
                },
                FactoryPendingState.Closed => current with { Pending = null },
                _ => current with { Pending = held with { State = read } },
            };
        });
    }

    private static string Body(string by) =>
        $"Proposed from Backlog's Factory map by {by}. It changes `{FactoryConfigurationFile.Path}`, the configuration "
        + "every delivery run of this repository follows once it merges; a run pins the commit it starts on. "
        + "Later edits made in Backlog before this merges are committed onto this branch.";

    /// <inheritdoc />
    public void Dispose() => _proposing.Dispose();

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
