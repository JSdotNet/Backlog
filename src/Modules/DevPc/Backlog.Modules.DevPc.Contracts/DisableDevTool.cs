using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Disables one tool on this PC (<see cref="IDevToolService.DisableAsync"/>).</summary>
public static class DisableDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Key">The catalog key of the row to disable.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key);
}
