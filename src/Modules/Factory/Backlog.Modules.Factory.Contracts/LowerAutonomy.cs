using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's autonomy lowered to a level by the person's click (local ADR 0094 §24). No MCP tool sends it.</summary>
public static class LowerAutonomy
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias, AutonomyLevel Target, string By);
}
