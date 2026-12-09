namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// Delivery's building blocks as the factory contract arranges them: each block's flows,
/// whether every lane of that flow must hold it, and the closed set of outcomes it reports.
/// Written down from the <b>Blocks</b> tables of
/// <c>JSdotNet/devbook:plugins/delivery/resources/engine-contract.md</c> under
/// <b>The Sequencer</b>; the factory contract names them and never restates them, so a block
/// delivery adds is added here.
/// </summary>
internal static class FactoryBlocks
{
    public const string FlowCode = "flow-code";
    public const string FlowSpec = "flow-spec";

    public const string UpdateBase = "phase-update-base";
    public const string Scope = "phase-scope";
    public const string Implement = "phase-implement";
    public const string Review = "phase-review";
    public const string Verify = "phase-verify";
    public const string ReportBack = "phase-report-back";
    public const string CreatePr = "phase-create-pr";
    public const string Ready = "ready";
    public const string PersonalValidation = "personal-validation";
    public const string Notification = "notification";
    public const string PrChecks = "pr-checks";

    /// <summary>One block: the flows it serves, whether it is required, and its outcomes.</summary>
    public sealed record Block(IReadOnlyList<string> Flows, bool Required, IReadOnlyList<string> Outcomes);

    private static readonly string[] Both = [FlowCode, FlowSpec];
    private static readonly string[] Code = [FlowCode];
    private static readonly string[] Spec = [FlowSpec];

    /// <summary>The phase blocks, the ready check and Personal Validation, by id.</summary>
    public static IReadOnlyDictionary<string, Block> Blocks { get; } = new Dictionary<string, Block>(StringComparer.Ordinal)
    {
        [UpdateBase] = new(Both, true, ["updated"]),
        [Scope] = new(Both, true, ["scoped", "escalate"]),
        ["phase-plan"] = new(Code, false, ["planned", "revise-scope"]),
        [Implement] = new(Code, true, ["built", "revise-scope"]),
        [Review] = new(Code, true, ["clean", "next-slice", "blockers"]),
        ["phase-build-test"] = new(Code, true, ["green", "red"]),
        [Verify] = new(Code, false, ["passed", "failed", "skipped"]),
        ["phase-spec-check"] = new(Code, false, ["aligned", "drift"]),
        ["phase-drafting"] = new(Spec, true, ["drafted", "revise-scope"]),
        ["phase-check-review"] = new(Spec, true, ["passed", "failed"]),
        [Ready] = new(Both, true, ["ready", "missing"]),
        [PersonalValidation] = new(Both, true, ["approve", "revise", "decline"]),
        [CreatePr] = new(Both, true, ["opened", "skipped"]),
        [ReportBack] = new(Both, true, ["reported", "skipped"]),
        ["phase-summary"] = new(Both, true, ["summarized"]),
    };

    /// <summary>The gate kinds' outcomes; a notification's by its mode.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Gates { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [PersonalValidation] = ["approve", "revise", "decline"],
        ["approval"] = ["approve", "revise", "decline"],
        ["notification ask"] = ["approve", "revise", "decline"],
        ["notification inform"] = ["sent"],
        ["dependencies"] = ["cleared", "parked"],
        ["no-impediment"] = ["cleared", "parked"],
        [PrChecks] = ["cleared", "parked"],
        ["in-iteration"] = ["cleared", "parked"],
    };

    /// <summary>The gates a host watches a fact for; each must time out.</summary>
    public static IReadOnlyList<string> FactGates { get; } = ["dependencies", "no-impediment", PrChecks, "in-iteration"];

    /// <summary>The kinds each flow's Scope derives; every one belongs to exactly one lane.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Kinds { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [FlowCode] = ["feature", "create", "refactor", "defect", "config", "dependency", "project"],
        [FlowSpec] = ["arc42", "domain", "tech", "design", "ai"],
    };

    /// <summary>A phase step's who-and-how: the fields of a <c>phases</c> entry.</summary>
    public static IReadOnlyList<string> WhoAndHow { get; } = ["agent", "skill", "model", "effort", "mcp", "before", "after"];

    /// <summary>Keys that would carry prompt text into a block.</summary>
    public static IReadOnlyList<string> PromptKeys { get; } = ["prompt", "instructions", "brief", "text"];

    /// <summary>The keys a gate object may carry.</summary>
    public static IReadOnlyList<string> GateKeys { get; } = ["kind", "purpose", "prompt", "show", "mode", "text", "timeout", "approvingReview", "appliesWhen"];
}
