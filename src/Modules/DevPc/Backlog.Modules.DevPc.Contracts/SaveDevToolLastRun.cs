using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Keeps the record of the last "Update all" run, so the pane shows it when it opens again (<see cref="IDevToolService.SaveLastRunAsync"/>).</summary>
public static class SaveDevToolLastRun
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Run">The run the pane just finished.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(DevToolLastRun Run);
}
