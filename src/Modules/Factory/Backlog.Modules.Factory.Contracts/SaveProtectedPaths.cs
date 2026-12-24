using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>The paths a repository's runs may not touch unasked, saved in its autonomy record on this device; they never enter the file.</summary>
public static class SaveProtectedPaths
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias, IReadOnlyList<string> ProtectedPaths, string By);
}
