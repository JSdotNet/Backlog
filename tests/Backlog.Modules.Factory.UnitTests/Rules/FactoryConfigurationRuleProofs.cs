using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.UnitTests.Sequencing;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// At least one proving test per rule in <see cref="FactoryConfigurationRules"/> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs as written and again with its rule knocked out, where it has to fail on
/// an assertion. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/factory/domain.invariants.md#factory-configuration</c>.
/// </summary>
public sealed class FactoryConfigurationRuleProofs
{
    private static JsonObject DefaultLanes() => JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();

    [ProofFact("factory.factory-configuration.passes-only-without-a-refusal")]
    public Task An_edit_that_fails_the_checker_is_never_committed_and_never_reaches_github() =>
        new FactoryConfigurationsTests().An_edit_that_fails_the_checker_is_never_committed_and_never_reaches_github();

    [ProofFact("factory.factory-configuration.bad-shape-is-refused-alone")]
    public void A_key_the_schema_does_not_hold_is_refused_shape_alone()
    {
        var configuration = DefaultLanes();
        configuration["extra"] = true;

        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)], FactoryChecker.Check(configuration));
    }

    [ProofFact("factory.factory-configuration.every-refusal-is-reported-once")]
    public void Two_unknown_keys_on_one_step_are_one_refusal()
    {
        var configuration = DefaultLanes();
        configuration["lanes"]!["feature"]!["steps"]!["implement"]!["withReview"] = "in-turns";
        configuration["lanes"]!["feature"]!["steps"]!["implement"]!["colour"] = "green";

        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.UnknownField, "lanes.feature.steps.implement")], FactoryChecker.Check(configuration));
    }

    [ProofFact("factory.factory-configuration.a-key-outside-a-steps-fields-is-refused")]
    public void The_retired_with_review_is_refused()
    {
        var configuration = DefaultLanes();
        configuration["lanes"]!["feature"]!["steps"]!["implement"]!["withReview"] = "in-turns";

        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.UnknownField, "lanes.feature.steps.implement")], FactoryChecker.Check(configuration));
    }

    [ProofFact("factory.factory-configuration.passes-only-without-a-refusal")]
    public Task A_stored_configuration_the_checker_refuses_is_not_exported() =>
        new FactoryConfigurationsTests().A_stored_configuration_the_checker_refuses_once_rewritten_becomes_the_draft();

    [ProofFact("factory.factory-configuration.passes-only-without-a-refusal")]
    public Task A_committed_file_the_checker_refuses_is_never_pinned() =>
        new FactorySequencingTests().A_committed_file_the_checker_refuses_is_refused_with_its_codes();
}
