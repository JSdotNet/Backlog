namespace Backlog.Modules.Factory.Contracts;

/// <summary>What raising a repository's autonomy to the next level needs, and which of it is missing.</summary>
public static class CheckAutonomyRaise
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    public sealed record Query(string RepositoryAlias, AutonomyLevel Target);
}
