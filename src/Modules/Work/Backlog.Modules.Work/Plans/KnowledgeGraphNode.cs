namespace Backlog.Modules.Work.Plans;

/// <summary>
/// One node of the generated knowledge graph, reduced to what a roadmap rollup reads.
/// </summary>
/// <param name="Id">The chapter reference, <c>&lt;path&gt;#&lt;slug&gt;</c>, in the form a roadmap
/// item's <c>KnowledgeRefs</c> use, so the two line up by string.</param>
/// <param name="Label">What to show for the chapter.</param>
/// <param name="Effort">The story points its <c>meta</c> block registered, as a non-negative
/// integer; <see langword="null"/> when it registered none or nothing readable.</param>
/// <param name="Roadmap">The roadmap item tag slugs its <c>meta</c> block names.</param>
public sealed record KnowledgeGraphNode(string Id, string Label, int? Effort, IReadOnlyList<string> Roadmap);
