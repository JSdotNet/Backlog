using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.Sessions;

/// <summary>
/// The Factory's answer to <c>start_run</c>'s sequencing half (local ADR 0094 §22): pins the run on
/// the repository's <c>.devbook/factory.json</c> at the commit <c>get_configuration</c> answered.
/// With the <c>factory</c> flag off it answers null and the run follows the built-in order.
/// </summary>
/// <param name="sequencing">The sequencer.</param>
/// <param name="repositories">Resolves an <c>owner/name</c> or an alias to the registry's
/// <c>(alias, owner/name)</c>, or null for a repository it does not know.</param>
/// <param name="features">The feature switches, or null, where the flag reads off.</param>
/// <param name="originOf">The worktree's <c>origin</c> as <c>owner/name</c>, or null; itself null, every worktree reads none.</param>
public sealed class FactoryRunSequencer(
    FactorySequencing sequencing,
    Func<string, (string Alias, string FullName)?> repositories,
    IAppFeatureSettings? features,
    Func<string, CancellationToken, Task<string?>>? originOf = null) : IDeliveryRunSequencer
{
    /// <inheritdoc />
    public async Task<DeliveryRunSequenced?> StartAsync(
        string worktree,
        string runId,
        string? repository,
        string skillId,
        string configuration,
        string? version,
        Guid? entryId,
        string? level,
        CancellationToken cancellationToken = default)
    {
        if (features?.IsEnabled(FactoryFeatures.Factory) != true) return null;

        // The configuration is the file's path, shared by every repository, so the repository
        // comes from elsewhere: the caller's repo, which an attended run may leave out; else the
        // one a run already pinned under this id, so a reattach finds it; else the worktree's
        // origin, which the runner read for get_configuration too.
        var named = string.IsNullOrWhiteSpace(repository)
            ? sequencing.PinnedRepository(runId) ?? (originOf is null ? null : await originOf(worktree, cancellationToken).ConfigureAwait(false))
            : repository;

        if (string.IsNullOrWhiteSpace(named) || repositories(named) is not { } resolved)
        {
            return new DeliveryRunSequenced(
                null,
                string.IsNullOrWhiteSpace(named)
                    ? "sequencer.no_repository: start_run names no repo, and the worktree has no origin remote to read one from."
                    : $"Backlog knows no repository '{named}'.");
        }

        try
        {
            var answer = await sequencing
                .StartAsync(worktree, runId, resolved.FullName, resolved.Alias, FlowOf(skillId), configuration, version, entryId, level, cancellationToken)
                .ConfigureAwait(false);
            return new DeliveryRunSequenced(answer, null);
        }
        catch (SequencerRefusal refusal)
        {
            return new DeliveryRunSequenced(null, $"{refusal.Code}: {refusal.Message}");
        }
    }

    /// <inheritdoc />
    public Task<DateTimeOffset?> ProjectManagerHoldAsync(string worktree, string runId, CancellationToken cancellationToken = default) =>
        features?.IsEnabled(FactoryFeatures.Factory) == true
            ? sequencing.PersonalValidationHoldAsync(runId, cancellationToken)
            : Task.FromResult<DateTimeOffset?>(null);

    /// <summary>The flow a skill id names — <c>flow-code</c> or <c>flow-spec</c>, with or
    /// without its plugin's prefix — or null, on which the kind alone picks the lane.</summary>
    internal static string? FlowOf(string? skillId)
    {
        var name = skillId?.Trim() ?? string.Empty;
        var colon = name.LastIndexOf(':');
        if (colon >= 0) name = name[(colon + 1)..];

        return name is "flow-code" or "flow-spec" ? name : null;
    }
}
