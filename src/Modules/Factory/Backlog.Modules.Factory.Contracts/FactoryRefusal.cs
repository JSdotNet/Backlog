namespace Backlog.Modules.Factory.Contracts;

/// <summary>
/// One refusal devbook's factory contract
/// (<c>JSdotNet/devbook:plugins/delivery/resources/factory-contract.md</c>) gives a
/// configuration: its <see cref="Code"/>, one of <see cref="FactoryRefusalCodes"/>, and where
/// it applies — a lane and step, a lane, or the configuration as a whole.
/// </summary>
/// <param name="Code">The contract's code, such as <c>unknown-step</c>.</param>
/// <param name="Where">Where it applies, as <c>lanes.&lt;lane&gt;.steps.&lt;step&gt;</c>,
/// <c>lanes.&lt;lane&gt;</c>, a top-level key, or the empty string for the whole
/// configuration.</param>
public sealed record FactoryRefusal(string Code, string Where);

/// <summary>
/// The contract's closed set of refusal codes, every one its checker table lists. A checker
/// reports every refusal it finds, each by code; a configuration that trips one stays a draft.
/// </summary>
public static class FactoryRefusalCodes
{
    /// <summary>Anything <c>factory.schema.json</c> refuses, or text that is not JSON.</summary>
    public const string Shape = "shape";

    /// <summary>A <c>phase</c> outside delivery's blocks for the lane's flow.</summary>
    public const string UnknownBlock = "unknown-block";

    /// <summary>A <c>prompt</c>, <c>instructions</c>, <c>brief</c> or <c>text</c> on a phase or
    /// check step.</summary>
    public const string PromptText = "prompt-text";

    /// <summary>A lane without a block delivery marks required for its flow.</summary>
    public const string MissingRequiredBlock = "missing-required-block";

    /// <summary>A kind of either flow no lane claims.</summary>
    public const string KindUnclaimed = "kind-unclaimed";

    /// <summary>A kind two lanes claim.</summary>
    public const string KindClaimedTwice = "kind-claimed-twice";

    /// <summary>A path from <c>first</c> to <c>phase-create-pr</c> that skips Personal
    /// Validation.</summary>
    public const string PersonalValidationBypassed = "personal-validation-bypassed";

    /// <summary>A <c>start</c> other than update-base then scope, or either inside a
    /// lane.</summary>
    public const string SharedStart = "shared-start";

    /// <summary>An <c>appliesWhen</c> key other than <c>target</c> and <c>paths</c>.</summary>
    public const string UnknownCondition = "unknown-condition";

    /// <summary>A condition on Personal Validation other than
    /// <c>target: "default-branch"</c>.</summary>
    public const string PersonalValidationCondition = "personal-validation-condition";

    /// <summary>A step set <c>together</c> or <c>sliced</c> that is the lane's <c>first</c>, is
    /// entered from any step before it but one phase step, follows a paired or <c>continue</c>
    /// step, or under <c>sliced</c> sends <c>next-slice</c> anywhere but that step; or a step set
    /// <c>continue</c> that is the lane's <c>first</c>, has no one phase step before it leading to
    /// it, or follows a step of a pair.</summary>
    public const string PairBroken = "pair-broken";

    /// <summary>A <c>continue</c> step whose <c>agent</c>, <c>model</c> or <c>effort</c> differs
    /// from what the step before it runs on, its own or its chain's.</summary>
    public const string ContinueDiverges = "continue-diverges";

    /// <summary><c>sliced</c> on a step whose previous step is not <c>phase-implement</c>.</summary>
    public const string SlicedWithoutSlices = "sliced-without-slices";

    /// <summary>A paired step whose hand-back outcome leads to a step before it, with no
    /// <c>budget</c> on that step.</summary>
    public const string HandBackUnbudgeted = "hand-back-unbudgeted";

    /// <summary>A cycle with no <c>budget</c> on any of its steps.</summary>
    public const string UnboundedCycle = "unbounded-cycle";

    /// <summary>A <c>next</c> key the block never reports.</summary>
    public const string UnknownOutcome = "unknown-outcome";

    /// <summary>A key outside the step's fields.</summary>
    public const string UnknownField = "unknown-field";

    /// <summary>Any key on Personal Validation but <c>gate</c>, <c>next</c>,
    /// <c>appliesWhen</c>.</summary>
    public const string PersonalValidationField = "personal-validation-field";

    /// <summary>A fact gate without a <c>timeout</c>.</summary>
    public const string FactGateTimeout = "fact-gate-timeout";

    /// <summary>A <c>pr-checks</c> gate reachable before Personal Validation.</summary>
    public const string PrChecksBeforeValidation = "pr-checks-before-validation";

    /// <summary>A <c>first</c> or <c>next</c> naming no step of the lane, other than
    /// <c>scope</c>.</summary>
    public const string UnknownStep = "unknown-step";

    /// <summary>An object <c>next</c> without an edge for an outcome the block reports.</summary>
    public const string MissingEdge = "missing-edge";

    /// <summary>Every code, in the contract's table order.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Shape, UnknownBlock, PromptText, MissingRequiredBlock, KindUnclaimed, KindClaimedTwice,
        PersonalValidationBypassed, SharedStart, UnknownCondition, PersonalValidationCondition,
        PairBroken, ContinueDiverges, SlicedWithoutSlices, HandBackUnbudgeted, UnboundedCycle, UnknownOutcome, UnknownField, PersonalValidationField,
        FactGateTimeout, PrChecksBeforeValidation, UnknownStep, MissingEdge,
    ];
}
