using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's autonomy raised one level by the person's click, once every precondition holds and Windows Hello confirms it (local ADR 0094 §24). No MCP tool sends it.</summary>
public static class RaiseAutonomy
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias, string By);
}
