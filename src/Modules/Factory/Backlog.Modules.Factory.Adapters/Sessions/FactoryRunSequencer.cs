using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.Adapters.Sessions;

/// <summary>
/// The Factory's answer to <c>start_run</c>'s sequencing half (local ADR 0081 §1): pins the run
/// on the repository's live configuration. Behind the <c>factory</c> flag: off, it answers null
/// and the run follows the built-in order, as the tools that would drive it are gone too.
/// </summary>
/// <param name="sequencing">The sequencer.</param>
/// <param name="repositories">Resolves an <c>owner/name</c> or an alias to the registry's
/// <c>(alias, owner/name)</c>, or null for a repository it does not know.</param>
/// <param name="features">The feature switches, or null in a host without them, where the flag
/// reads off.</param>
public sealed class FactoryRunSequencer(
    FactorySequencing sequencing,
    Func<string, (string Alias, string FullName)?> repositories,
    IAppFeatureSettings? features) : IDeliveryRunSequencer
{
    /// <inheritdoc />
    public async Task<DeliveryRunSequenced?> StartAsync(
        string worktree,
        string runId,
        string? repository,
        string configuration,
        Guid? entryId,
        CancellationToken cancellationToken = default)
    {
        if (features?.IsEnabled(FactoryFeatures.Factory) != true) return null;

        // The configuration is the repository's alias, so a caller that sent no repository is
        // still pinned on the right one.
        if (repositories(string.IsNullOrWhiteSpace(repository) ? configuration : repository) is not { } resolved)
        {
            return new DeliveryRunSequenced(null, $"Backlog knows no repository '{repository ?? configuration}'.");
        }

        try
        {
            var answer = await sequencing
                .StartAsync(worktree, runId, resolved.FullName, resolved.Alias, configuration, entryId, cancellationToken)
                .ConfigureAwait(false);
            return new DeliveryRunSequenced(answer, null);
        }
        catch (SequencerRefusal refusal)
        {
            return new DeliveryRunSequenced(null, $"{refusal.Code}: {refusal.Message}");
        }
    }
}
