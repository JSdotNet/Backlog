using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// Delivery's building blocks as the factory contract arranges them: each block's flows,
/// whether every lane of that flow must hold it, the closed set of outcomes it reports, and
/// the one outcome that hands work back if the block is paired (the <b>Hands back</b>
/// column).
/// Written down from the <b>Blocks</b> tables of
/// <c>JSdotNet/devbook:plugins/delivery/resources/engine-contract.md</c> under
/// <b>The Sequencer</b>; the factory contract names them and never restates them, so a block
/// delivery adds is added here. It holds the names of more than one release:
/// <see cref="Plan"/> beside <see cref="Structure"/> and <see cref="Reproduce"/>.
/// </summary>
/// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
internal static class FactoryBlocks
{
    public const string FlowCode = "flow-code";
    public const string FlowSpec = "flow-spec";

    public const string UpdateBase = "phase-update-base";
    public const string Scope = "phase-scope";
    public const string Plan = "phase-plan";
    public const string Structure = "phase-structure";
    public const string Reproduce = "phase-reproduce";
    public const string Implement = "phase-implement";
    public const string Drafting = "phase-drafting";
    public const string Review = "phase-review";
    public const string Verify = "phase-verify";
    public const string ReportBack = "phase-report-back";
    public const string CreatePr = "phase-create-pr";
    public const string Ready = "ready";
    public const string PersonalValidation = "personal-validation";
    public const string Notification = "notification";
    public const string PrChecks = "pr-checks";

    /// <summary>One block: the flows it serves, whether it is required, its outcomes, and the
    /// outcome that hands back to the step before it, or null for a block that never does.</summary>
    public sealed record Block(IReadOnlyList<string> Flows, bool Required, IReadOnlyList<string> Outcomes, string? HandsBack = null);

    private static readonly string[] Both = [FlowCode, FlowSpec];
    private static readonly string[] Code = [FlowCode];
    private static readonly string[] Spec = [FlowSpec];

    /// <summary>The phase blocks, the ready check and Personal Validation, by id.</summary>
    public static IReadOnlyDictionary<string, Block> Blocks { get; } = new Dictionary<string, Block>(StringComparer.Ordinal)
    {
        [UpdateBase] = new(Both, true, ["updated"]),
        [Scope] = new(Both, true, ["scoped", "escalate"]),
        [Plan] = new(Code, false, ["planned", "revise-scope"]),
        [Structure] = new(Code, false, ["structured", "revise-scope"]),
        [Reproduce] = new(Code, false, ["reproduced", "revise-scope"]),
        [Implement] = new(Code, true, ["built", "revise-scope"]),
        [Review] = new(Code, true, ["clean", "next-slice", "blockers"], "blockers"),
        ["phase-build-test"] = new(Code, true, ["green", "red"], "red"),
        [Verify] = new(Code, false, ["passed", "failed", "skipped"], "failed"),
        ["phase-spec-check"] = new(Code, false, ["aligned", "drift"], "drift"),
        [Drafting] = new(Spec, true, ["drafted", "revise-scope"]),
        ["phase-check-review"] = new(Spec, true, ["passed", "failed"], "failed"),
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

    /// <summary>The kinds each flow's Scope derives; every one belongs to exactly one lane. The
    /// architecture folder's is spelled as its area, and a configuration may name it by either
    /// folder name (<see cref="SameKind"/>).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Kinds { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [FlowCode] = ["feature", "create", "refactor", "defect", "config", "dependency", "project"],
        [FlowSpec] = [.. DevbookPaths.FolderNames],
    };

    /// <summary>Whether two spellings name one kind: <c>arc42</c> and <c>architecture</c> are
    /// the same devbook folder; any other kind is only itself.</summary>
    /// <remarks>Term: .devbook/domain/factory/domain.md#factory-lane</remarks>
    public static bool SameKind(string? left, string? right) => DevbookPaths.SameArea(left, right);

    /// <summary>A phase step's who-and-how: the fields of a <c>phases</c> entry.</summary>
    public static IReadOnlyList<string> WhoAndHow { get; } = ["agent", "skill", "model", "effort", "mcp", "before", "after"];

    /// <summary>Keys that would carry prompt text into a block.</summary>
    public static IReadOnlyList<string> PromptKeys { get; } = ["prompt", "instructions", "brief", "text"];

    /// <summary>The <c>withPrevious</c> modes that pair a step with the one before it, the two
    /// overlapping; <c>in-turns</c>, the default, and <see cref="Continue"/> pair nothing.</summary>
    public static IReadOnlyList<string> PairModes { get; } = ["together", "sliced"];

    /// <summary>The <c>withPrevious</c> mode that runs a step after the one before it, in that
    /// step's session.</summary>
    public const string Continue = "continue";

    /// <summary>What decides the session a step runs in, so a chain of <see cref="Continue"/>
    /// steps holds one value of each.</summary>
    public static IReadOnlyList<string> SessionFields { get; } = ["agent", "model", "effort"];

    /// <summary>The keys a gate object may carry.</summary>
    public static IReadOnlyList<string> GateKeys { get; } = ["kind", "purpose", "prompt", "show", "mode", "text", "timeout", "approvingReview", "appliesWhen"];
}
