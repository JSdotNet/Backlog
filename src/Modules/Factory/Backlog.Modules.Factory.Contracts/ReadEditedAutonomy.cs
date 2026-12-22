namespace Backlog.Modules.Factory.Contracts;

/// <summary>A repository's autonomy record with the policy as this device edits it, for the Factory tab's panel.</summary>
public static class ReadEditedAutonomy
{
    /// <summary>The request the Factory tab sends, by the registry's alias of the repository.</summary>
    public sealed record Query(string RepositoryAlias);
}
