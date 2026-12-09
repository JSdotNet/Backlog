namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>
/// Tests that knock rules out run alone, like the kit's own rule-off cases: a knockout changes
/// the rule for the whole process, and the sample's numbering is shared.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProofHarnessCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Proof harness";
}
