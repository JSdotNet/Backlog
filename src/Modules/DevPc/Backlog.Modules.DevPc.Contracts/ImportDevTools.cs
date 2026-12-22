using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Imports rows from catalog JSON into the catalog (<see cref="IDevToolService.ImportAsync"/>).</summary>
public static class ImportDevTools
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Json">The catalog JSON the person pasted or picked.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Json);
}
