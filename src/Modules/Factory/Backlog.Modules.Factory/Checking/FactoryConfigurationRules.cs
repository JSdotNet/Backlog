using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// The rules a factory configuration is held to, one per ruled invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#factory-configuration</c> (local ADR 0079). Each is
/// asked through <see cref="Guard{T}.Check"/>, and the asker answers the contract's own code from
/// <see cref="FactoryRefusalCodes"/>: no rule id reaches a caller.
/// </summary>
public static class FactoryConfigurationRules
{
    /// <summary>Asked with the refusals <see cref="FactoryChecker"/> answered, before the
    /// configuration is proposed, exported or pinned.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-configuration-passes-only-when-it-trips-no-refusal</remarks>
    public static readonly Guard<IReadOnlyCollection<FactoryRefusal>> PassesOnlyWithoutARefusal =
        Rule.Guard<IReadOnlyCollection<FactoryRefusal>>(
            "factory.factory-configuration.passes-only-without-a-refusal",
            refusals => refusals.Count == 0,
            refusals => $"The configuration trips {refusals.Count} of the contract's refusals.");

    /// <summary>Asked with the parsed configuration, before any other rule reads it.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-configuration-that-breaks-the-schema-is-refused-shape-alone</remarks>
    public static readonly Guard<JsonNode?> BadShapeIsRefusedAlone = Rule.Guard<JsonNode?>(
        "factory.factory-configuration.bad-shape-is-refused-alone",
        FactoryShape.IsValid,
        "The configuration does not have the schema's shape.");

    /// <summary>Asked with the refusals found so far and the next one.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-every-refusal-found-is-reported</remarks>
    public static readonly Guard<(IReadOnlyCollection<FactoryRefusal> Found, FactoryRefusal Refusal)> EveryRefusalIsReportedOnce =
        Rule.Guard<(IReadOnlyCollection<FactoryRefusal> Found, FactoryRefusal Refusal)>(
            "factory.factory-configuration.every-refusal-is-reported-once",
            next => !next.Found.Contains(next.Refusal),
            next => $"{next.Refusal.Code} is reported at '{next.Refusal.Where}' already.");

    /// <summary>Asked with a key a step or its gate carries, and the keys that one may carry.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-the-retired-withreview-is-refused</remarks>
    public static readonly Guard<(string Key, IReadOnlyCollection<string> Allowed)> AKeyOutsideAStepsFieldsIsRefused =
        Rule.Guard<(string Key, IReadOnlyCollection<string> Allowed)>(
            "factory.factory-configuration.a-key-outside-a-steps-fields-is-refused",
            field => field.Allowed.Contains(field.Key),
            field => $"'{field.Key}' is not one of the fields of the step or its gate.");
}
