namespace Backlog.Modules.Brain.UnitTests;

/// <summary>
/// The test classes that record a Brain folder. <c>DevbookDatabaseLocation</c>
/// holds one Brain root for the process — recording one replaces the last — so
/// two classes recording their own at once would each see the other's. One
/// collection runs them one after the other.
/// </summary>
[CollectionDefinition(Name)]
public sealed class BrainRootCollection
{
    public const string Name = "Brain root";
}
