using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Enables one tool on this PC (<see cref="IDevToolService.EnableAsync"/>).</summary>
public static class EnableDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Key">The catalog key of the row to enable.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key);
}
