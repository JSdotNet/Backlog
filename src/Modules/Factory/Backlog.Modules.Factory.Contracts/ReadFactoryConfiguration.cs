namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's factory configuration as the Factory tab draws it: the committed file read from the clone or the default branch, checked, with this device's draft beside it.</summary>
public static class ReadFactoryConfiguration
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    public sealed record Query(string RepositoryAlias);
}
