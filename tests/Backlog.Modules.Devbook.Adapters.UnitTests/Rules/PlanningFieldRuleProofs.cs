using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per planning-field rule on <c>DevbookGraphBuilder</c> (local ADR 0079 §4):
/// what a chapter's <c>roadmap</c> and <c>effort</c> become on its node. The id is the
/// invariant's <c>rule:</c> in <c>.devbook/domain/devbook/domain.invariants.md</c>.
/// </summary>
public sealed class PlanningFieldRuleProofs
{
    private static DevbookGraphNode Read(params (string Field, object? Value)[] meta)
    {
        var node = new DevbookGraphNode(".devbook/domain/work/domain.task.md", "file");
        DevbookGraphBuilder.ApplyMeta(node, meta.ToDictionary(entry => entry.Field, entry => entry.Value), folder: null);
        return node;
    }

    [ProofFact("devbook.planning-fields.roadmap-draws-no-edge")]
    public void A_roadmap_contribution_is_an_attribute_and_no_reference()
    {
        var node = Read(("roadmap", "Proven domain rules"));

        Assert.False(node.References.ContainsKey("roadmap"));
        Assert.Contains(node.Attributes, attribute => attribute.Name == "roadmap");
    }

    [ProofFact("devbook.planning-fields.unreadable-effort-is-no-estimate")]
    public void A_negative_effort_is_no_estimate()
    {
        var node = Read(("effort", "-3"));

        Assert.Null(node.Effort);
    }
}
