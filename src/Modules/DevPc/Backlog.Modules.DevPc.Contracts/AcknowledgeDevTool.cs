using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Acknowledges a row's requirement, or withdraws the acknowledgement (<see cref="IDevToolService.AcknowledgeAsync"/>).</summary>
public static class AcknowledgeDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Key">The catalog key of the row.</param>
    /// <param name="Acknowledged">Whether the row's requirement is acknowledged or the acknowledgement withdrawn.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key, bool Acknowledged);
}
