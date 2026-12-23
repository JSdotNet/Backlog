using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights.Contracts;

/// <summary>Drops what the session figures cached, so the next read reads the sessions again.</summary>
public static class RefreshAssistantSessions
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    [OutsideUnitOfWork(InsightsUseCases.ACacheOfItsOwn)]
    public sealed record Command;
}
