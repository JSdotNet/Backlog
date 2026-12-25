using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Lets one row follow the list again on this PC (<see cref="IDevToolService.FollowListAsync"/>).</summary>
public static class FollowDevToolList
{
    /// <summary>The request Settings sends.</summary>
    /// <param name="Key">The catalog key of the row.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key);
}
