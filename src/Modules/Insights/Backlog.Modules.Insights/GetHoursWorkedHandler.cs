using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetHoursWorked.Query"/> over the module's derivation, <see cref="IHoursWorkedInsights"/>.</summary>
public sealed class GetHoursWorkedHandler(IHoursWorkedInsights hoursWorkedInsights) : IQueryHandler<GetHoursWorked.Query, InsightResult<HoursWorkedInsight>>
{
    public Task<InsightResult<HoursWorkedInsight>> Handle(GetHoursWorked.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return hoursWorkedInsights.GetHoursWorkedAsync(query.Scope, cancellationToken);
    }
}
