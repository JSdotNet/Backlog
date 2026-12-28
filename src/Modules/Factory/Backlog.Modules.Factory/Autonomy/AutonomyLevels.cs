using System.Text.Json;
using Backlog.Modules.Factory.Contracts;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// The autonomy levels as devbook's contract spells them — <c>manual</c>, <c>assisted</c>,
/// <c>factory</c>, <c>dark</c> — and the committed ceiling a repository's
/// <c>.devbook/config.json</c> carries (local ADR 0094 §24).
/// </summary>
public static class AutonomyLevels
{
    /// <summary>The ceiling taking the place of a level above it.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-run-applies-the-lower-of-level-and-ceiling</remarks>
    public static readonly Effect ARunAppliesTheLowerOfLevelAndCeiling =
        Rule.Effect("factory.autonomy-record.a-run-applies-the-lower-of-level-and-ceiling");

    /// <summary>A run's pinned level taking the place of a repository's level above it.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-runs-level-only-falls</remarks>
    public static readonly Effect ARunsLevelOnlyFalls = Rule.Effect("factory.sequencer-run.a-runs-level-only-falls");

    /// <summary>Asked with a run's effective level and the record's auto-merge switch.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-the-queue-merges-only-at-dark-or-at-factory-with-auto-merge-on</remarks>
    public static readonly Guard<(AutonomyLevel Level, bool AutoMerge)> MergesOnlyAtDarkOrFactoryWithAutoMerge =
        Rule.Guard<(AutonomyLevel Level, bool AutoMerge)>(
            "factory.merge-queue.merges-only-at-dark-or-factory-with-auto-merge",
            run => run.Level == AutonomyLevel.Dark || (run.Level == AutonomyLevel.Factory && run.AutoMerge),
            "The queue merges at Dark, and at Factory with auto-merge on.");

    /// <summary>The policy key the ceiling is committed under.</summary>
    public const string CeilingPolicyKey = "autonomy.ceiling";

    /// <summary>Where the ceiling is committed, relative to the repository root.</summary>
    public const string ConfigPath = FactoryConfigurationFile.StackConfigPath;

    /// <summary>The ceiling a repository that commits none has.</summary>
    public const AutonomyLevel DefaultCeiling = AutonomyLevel.Assisted;

    /// <summary>The level's name as the contract spells it.</summary>
    public static string Name(AutonomyLevel level) => level switch
    {
        AutonomyLevel.Manual => "manual",
        AutonomyLevel.Assisted => "assisted",
        AutonomyLevel.Factory => "factory",
        AutonomyLevel.Dark => "dark",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, null),
    };

    /// <summary>The level a contract name spells, or null for anything else — case matters,
    /// as it does to devbook's checker.</summary>
    public static AutonomyLevel? Parse(string? name) => name switch
    {
        "manual" => AutonomyLevel.Manual,
        "assisted" => AutonomyLevel.Assisted,
        "factory" => AutonomyLevel.Factory,
        "dark" => AutonomyLevel.Dark,
        _ => null,
    };

    /// <summary>The level a run applies: the lower of the repository's level and its
    /// ceiling.</summary>
    public static AutonomyLevel Effective(AutonomyLevel level, AutonomyLevel ceiling) =>
        ARunAppliesTheLowerOfLevelAndCeiling.Apply(level, ceiling, static (held, cap) => held <= cap ? held : cap);

    /// <summary>The level a run in flight applies: the one it was <paramref name="pinned"/> at, or
    /// the repository's level <paramref name="now"/> when that is lower.</summary>
    public static AutonomyLevel InFlight(AutonomyLevel pinned, AutonomyLevel now) =>
        ARunsLevelOnlyFalls.Apply(now, pinned, static (held, start) => held < start ? held : start);

    /// <summary>
    /// Whether Backlog's merge queue merges at <paramref name="level"/> (local ADR 0094 §27): at
    /// Dark, and at Factory once the person switches the record's auto-merge on. The caller
    /// passes a run's effective level and the switch as the record holds it now, so lowering the
    /// level or switching auto-merge off stops the next merge alike.
    /// </summary>
    public static bool QueueMerges(AutonomyLevel level, bool autoMerge) =>
        MergesOnlyAtDarkOrFactoryWithAutoMerge.Check((level, autoMerge));

    /// <summary>
    /// The ceiling <c>.devbook/config.json</c>'s text commits: <c>policy["autonomy.ceiling"]</c>.
    /// A missing file (null), a file that is not a JSON object, no <c>policy</c>, no key, or a
    /// value devbook's checker would refuse all read <see cref="DefaultCeiling"/> — never
    /// higher, so a damaged file can only hold a repository down.
    /// </summary>
    public static AutonomyLevel ReadCeiling(string? configJson)
    {
        if (string.IsNullOrWhiteSpace(configJson)) return DefaultCeiling;

        try
        {
            using var document = JsonDocument.Parse(configJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
            });

            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("policy", out var policy)
                && policy.ValueKind == JsonValueKind.Object
                && policy.TryGetProperty(CeilingPolicyKey, out var ceiling)
                && ceiling.ValueKind == JsonValueKind.String
                && Parse(ceiling.GetString()) is { } level
                    ? level
                    : DefaultCeiling;
        }
        catch (JsonException)
        {
            return DefaultCeiling;
        }
    }
}
