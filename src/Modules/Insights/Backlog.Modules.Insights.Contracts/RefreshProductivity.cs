using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights.Contracts;

/// <summary>Drops what the productivity figures of a scope cached, so the next read asks the providers again.</summary>
public static class RefreshProductivity
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    [OutsideUnitOfWork(InsightsUseCases.ACacheOfItsOwn)]
    public sealed record Command(InsightsScope Scope);
}
