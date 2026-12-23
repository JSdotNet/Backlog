using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights.Contracts;

/// <summary>Drops the drift issues cached, so the next read asks GitHub again.</summary>
public static class RefreshDrift
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    [OutsideUnitOfWork(InsightsUseCases.ACacheOfItsOwn)]
    public sealed record Command;
}
