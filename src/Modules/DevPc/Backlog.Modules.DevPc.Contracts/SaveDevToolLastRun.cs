using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Keeps the record of the last "Update all" run, so the Overview shows it when it opens again (<see cref="IDevToolService.SaveLastRunAsync"/>).</summary>
public static class SaveDevToolLastRun
{
    /// <summary>The request the Overview sends.</summary>
    /// <param name="Run">The run that just finished.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(DevToolLastRun Run);
}
