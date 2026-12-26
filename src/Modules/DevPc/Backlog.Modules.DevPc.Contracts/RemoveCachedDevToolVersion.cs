using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Deletes one cached version of a tool (<see cref="IDevToolService.RemoveCachedVersionAsync"/>).</summary>
public static class RemoveCachedDevToolVersion
{
    /// <summary>The request; no screen sends it.</summary>
    /// <param name="Key">The catalog key of the row.</param>
    /// <param name="Version">The cached version to delete.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key, string Version);
}
