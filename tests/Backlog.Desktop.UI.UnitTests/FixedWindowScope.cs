namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A window that shows one repository, or the Brain, whatever else is picked.</summary>
internal sealed class FixedWindowScope(string repositoryAlias) : IDevbookWindowScope
{
    public string RepositoryAlias { get; } = repositoryAlias;
}
