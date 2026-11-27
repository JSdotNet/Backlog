namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The harness tests whose import lays a plan out on the roadmap, run one at a time and
/// apart from every other harness.
/// <para>
/// Laying out reads each repository's devbook database through
/// <c>DevbookDatabaseLocation</c>, whose resolver is process-wide and set by the harness
/// that started last. Run beside the other harness tests, a harness that started after
/// this one and was disposed first leaves the import asking a disposed provider
/// (<see cref="ObjectDisposedException"/>). The app composes one host per process, so this
/// is a hazard of the test host only.
/// </para>
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RoadmapImportCollection
{
    public const string Name = "Roadmap import over the harness";
}
