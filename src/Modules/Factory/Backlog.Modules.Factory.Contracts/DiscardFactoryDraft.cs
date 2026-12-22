using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>A draft this device kept of a repository's factory configuration, thrown away, and the configuration read again.</summary>
public static class DiscardFactoryDraft
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias);
}
