using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights.Contracts;

/// <summary>Drops what the spend figures cached, so the next read asks the providers again.</summary>
public static class RefreshSpend
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    [OutsideUnitOfWork(InsightsUseCases.ACacheOfItsOwn)]
    public sealed record Command;
}
