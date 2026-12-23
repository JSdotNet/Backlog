using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's autonomy policy - limits, switches, reviewer and auto-merge - proposed in its .devbook/factory.json through the configuration's pull request; the level never travels with it.</summary>
public static class ProposeAutonomyPolicy
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RepositoryAlias, AutonomyLimits Limits, AutonomySwitches Switches, AutonomyReviewer Reviewer, bool AutoMerge, string By);
}
