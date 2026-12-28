using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Updates every row an "Update all" takes, as the Overview's Update all starts it (<see cref="IDevToolService.UpdateAllWithProgressAsync"/>).</summary>
public static class UpdateAllDevTools
{
    /// <summary>The request the Overview sends.</summary>
    /// <param name="Progress">Where each step's progress is reported while the run goes, or null for none.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(IProgress<DevToolRunProgress>? Progress);
}
