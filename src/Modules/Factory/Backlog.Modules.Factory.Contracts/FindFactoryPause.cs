namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's pause, as the Factory map shows it, or null while it is not paused.</summary>
public static class FindFactoryPause
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    public sealed record Query(string RepositoryAlias);
}
