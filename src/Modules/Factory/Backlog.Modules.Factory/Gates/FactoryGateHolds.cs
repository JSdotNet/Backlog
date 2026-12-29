using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.Gates;

/// <summary>The Personal Validation gates the sequencer holds for a repository's project manager,
/// as a check-in releases them. With the <c>factory</c> flag off it releases none.</summary>
/// <remarks>Rule: local ADR 0094 §17</remarks>
/// <param name="sequencing">The sequencer.</param>
/// <param name="features">The feature switches, or null, where the flag reads off.</param>
public sealed class FactoryGateHolds(FactorySequencing sequencing, IAppFeatureSettings? features = null) : IProjectManagerHolds
{
    /// <inheritdoc />
    public ProjectManagerDuty Duty => ProjectManagerDuty.Gates;

    /// <inheritdoc />
    public Task<int> ReleaseAsync(string repository, CancellationToken cancellationToken = default) =>
        features?.IsEnabled(FactoryFeatures.Factory) == true
            ? sequencing.ReleaseHoldsAsync(repository, cancellationToken)
            : Task.FromResult(0);
}
