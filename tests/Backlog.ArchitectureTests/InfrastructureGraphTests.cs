namespace Backlog.ArchitectureTests;

/// <summary>
/// The shape of <c>src/Infrastructure</c> as a whole: its project references
/// run one way. Whether a project may reference a module at all is
/// <see cref="InfrastructureKnowsNoContextTests"/>'s rule (local ADR 0085 §13).
///
/// <para><see cref="ModuleBoundaryTests.Backlog_Infrastructure_GitHub_never_reaches_for_the_file_system_adapter"/>
/// pins one edge. <c>Backlog.Infrastructure.FileSystem</c> went on to reference
/// the Devbook and Sqlite adapters as well and eight module projects, and nothing
/// noticed, because nothing looked at the graph rather than at an edge
/// (issue #741). These rules look at the graph.</para>
/// </summary>
public class InfrastructureGraphTests
{
    /// <summary>
    /// A cycle between two adapters fails the build, so the build is not what
    /// this stops. What it stops is the fix somebody reaches for to make a cycle
    /// legal — a shared project split out from under both, which is the cycle
    /// with an extra node — and it says which projects form the loop, which the
    /// compiler's error does not.
    /// </summary>
    [Fact]
    public void The_infrastructure_reference_graph_is_acyclic()
    {
        var graph = InfrastructureGraph();

        Assert.NotEmpty(graph);

        var cycle = FindCycle(graph);

        Assert.True(
            cycle is null,
            "The project references under src/Infrastructure form a cycle: "
            + (cycle is null ? string.Empty : string.Join(" -> ", cycle)));
    }

    /// <summary>
    /// The rule above is only as good as the helpers they ask, and a
    /// helper that stopped finding anything would turn it green rather than
    /// red. These feed it a graph with the defect in it.
    /// </summary>
    [Fact]
    public void FindCycle_names_every_project_in_the_loop()
    {
        var graph = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = ["B"],
            ["B"] = ["C"],
            ["C"] = ["A"],
            ["D"] = ["A"]
        };

        var cycle = FindCycle(graph);

        Assert.NotNull(cycle);
        Assert.Equal(cycle[0], cycle[^1]);
        Assert.Equal(new[] { "A", "B", "C" }, cycle.Skip(1).Order(StringComparer.Ordinal));
    }

    /// <inheritdoc cref="FindCycle_names_every_project_in_the_loop" />
    [Fact]
    public void FindCycle_finds_nothing_in_a_graph_that_only_fans_in()
    {
        var graph = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = ["B", "C"],
            ["B"] = ["C"],
            ["C"] = []
        };

        Assert.Null(FindCycle(graph));
    }
    /// <summary>Each project under <c>src/Infrastructure</c>, with the projects
    /// under <c>src/Infrastructure</c> it references.</summary>
    private static Dictionary<string, IReadOnlyCollection<string>> InfrastructureGraph()
    {
        var projects = Repository.ProjectsUnder("src", "Infrastructure").ToList();
        var names = projects
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return projects.ToDictionary(
            project => Path.GetFileNameWithoutExtension(project.Name),
            project => (IReadOnlyCollection<string>)[.. Repository.ReferencedProjectNames(project).Where(names.Contains)],
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A cycle in <paramref name="graph"/> as the path that closes it — the
    /// first project repeated at the end — or <see langword="null"/> when the
    /// graph has none. A depth-first walk that remembers the path it is on: a
    /// reference back into that path is the cycle.
    /// </summary>
    internal static List<string>? FindCycle(IReadOnlyDictionary<string, IReadOnlyCollection<string>> graph)
    {
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = new List<string>();

        foreach (var start in graph.Keys.Order(StringComparer.Ordinal))
        {
            var cycle = Visit(start);
            if (cycle is not null) return cycle;
        }

        return null;

        List<string>? Visit(string node)
        {
            var onPath = path.FindIndex(step => step.Equals(node, StringComparison.OrdinalIgnoreCase));
            if (onPath >= 0) return [.. path[onPath..], node];
            if (!done.Add(node)) return null;

            path.Add(node);

            foreach (var next in graph.TryGetValue(node, out var references) ? references : [])
            {
                var cycle = Visit(next);
                if (cycle is not null) return cycle;
            }

            path.RemoveAt(path.Count - 1);
            return null;
        }
    }
}
