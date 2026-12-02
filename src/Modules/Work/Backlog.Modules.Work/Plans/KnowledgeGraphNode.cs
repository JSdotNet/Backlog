namespace Backlog.Modules.Work.Plans;

/// <summary>
/// One node of the generated knowledge graph, reduced to what a roadmap rollup
/// reads: what it is called, the effort it registered, and the roadmap item tags it
/// contributes to.
/// </summary>
/// <param name="Id">The chapter reference, <c>&lt;path&gt;#&lt;slug&gt;</c> — the
/// same opaque form a roadmap item's <c>KnowledgeRefs</c> use, so a direct
/// reference and a node line up by string.</param>
/// <param name="Label">What to show for the chapter.</param>
/// <param name="Effort">The story points its <c>meta</c> block registered, parsed
/// to a non-negative integer, or <see langword="null"/> when it registered none or
/// registered something unreadable — this side is a reader.</param>
/// <param name="Roadmap">The roadmap item tag slugs its <c>meta</c> block names.</param>
public sealed record KnowledgeGraphNode(string Id, string Label, int? Effort, IReadOnlyList<string> Roadmap);
