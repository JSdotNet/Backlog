using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>An edit of a repository's factory configuration: proposed as a pull request when the contract passes it, kept as a draft on this device when it refuses it.</summary>
public static class SaveFactoryConfiguration
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias, string Configuration, string By);
}
