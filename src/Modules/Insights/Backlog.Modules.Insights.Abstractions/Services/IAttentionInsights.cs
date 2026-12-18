using Backlog.Modules.Insights.Abstractions.Insights;

namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>
/// What the Overview's Needs-you list asks for: the things across the Insights view's tabs
/// that need the person, for the scope in view. A derivation over each tab's own insight,
/// so the list cannot disagree with the tab; a source those cannot read is skipped. No
/// cache of its own.
/// </summary>
/// <remarks>Feature: .devbook/domain/insights/features.md#what-needs-you</remarks>
public interface IAttentionInsights
{
    /// <summary>The Needs-you items for <paramref name="scope"/>, in rule order: drift,
    /// roadmap items behind, providers past budget, rework. Always a value — an empty one
    /// is <see cref="NeedsYouInsight.NothingNeedsYou"/>.</summary>
    Task<NeedsYouInsight> GetNeedsYouAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);
}
