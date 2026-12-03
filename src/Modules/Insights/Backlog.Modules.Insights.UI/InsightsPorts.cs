using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.UI;

/// <summary>
/// The seven insights the Insights view's tabs draw from, handed to
/// <see cref="InsightsAiContentSource"/> as one thing.
/// </summary>
/// <remarks>
/// One parameter rather than seven because the source reads them as a set — every
/// tab's figures, in the tabs' order — and a constructor eleven parameters long
/// would make that set look like eleven unrelated collaborators. They are the same
/// scoped instances the parts inject, so a figure the assistant is sent comes out of
/// the cache the part on screen already filled.
/// </remarks>
internal sealed record InsightsPorts(
    IProductivityInsights Productivity,
    ITaskInsights Tasks,
    ISessionInsights Sessions,
    IHoursWorkedInsights HoursWorked,
    IDriftInsights Drift,
    ICostInsights Cost,
    IAttentionInsights Attention);
