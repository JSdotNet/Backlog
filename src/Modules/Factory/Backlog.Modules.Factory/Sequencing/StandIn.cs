using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>What the stand-in makes of a Personal Validation at Factory or Dark.</summary>
public enum StandInOutcome
{
    /// <summary>A switch sends the change to the person; the stand-in does not answer.</summary>
    ToPerson,

    /// <summary>Not every check has answered yet, or no reviewer is available: the gate keeps
    /// waiting, and a person may still answer it.</summary>
    Wait,

    /// <summary>A merge check failed or the reviewer did not approve: back to the lane's revise
    /// edge, within its limit.</summary>
    Revise,

    /// <summary>The reviewer approved and every merge check passed.</summary>
    Approve,
}

/// <summary>The stand-in's verdict, with the reason a person reads.</summary>
public sealed record StandInVerdict(StandInOutcome Outcome, string Reason, string? Provider = null, string? Model = null);

/// <summary>
/// Who answers Personal Validation at Factory and Dark (local ADR 0094 §26; devbook's engine
/// contract, <b>Autonomy</b>): a reviewer on another provider plus every merge check, unless a
/// switch sends the change to the person. Pure: the facts are its caller's to read.
/// </summary>
public static class StandIn
{
    /// <summary>The paths that are always protected, whatever the record lists: committed
    /// configuration, workflows, licences and deploy files.</summary>
    public static IReadOnlyList<string> AlwaysProtected { get; } =
        [".devbook/config.json", ".github/workflows/**", "LICENSE", "LICENSE.*", "infra/**", "**/*.bicep"];

    /// <summary>The devbook, decision records included: a change touching it is the person's to
    /// approve, except under <see cref="Specs"/> (local ADR 0094 §17). Ask
    /// <see cref="IsDecisionRecord"/>, which reads both.</summary>
    public static IReadOnlyList<string> DecisionRecords { get; } = [".devbook/**"];

    /// <summary>The requirement and invariant chapters, which <see cref="DecisionRecords"/> leaves
    /// out: they are proof, not a decision (local ADR 0094 §17).</summary>
    public static IReadOnlyList<string> Specs { get; } =
        [".devbook/domain/**/requirements*.md", ".devbook/domain/**/*invariants*.md"];

    /// <summary>Whether <paramref name="path"/> is a decision record or another devbook chapter
    /// that is no requirement or invariant.</summary>
    public static bool IsDecisionRecord(string path) =>
        DecisionRecords.Any(glob => GateConditions.Matches(glob, path))
        && !Specs.Any(glob => GateConditions.Matches(glob, path, whenUnsure: false));

    private static bool IsProtected(string path, AutonomyRecord record) =>
        AlwaysProtected.Concat(record.ProtectedPaths).Any(glob => GateConditions.Matches(glob, path));

    /// <summary>The switches first — a spec lane or a decision record while devbook changes are
    /// on, a protected path, or unreadable changes while protected areas are on go to the
    /// person — then the run's merge checks from the outcomes its blocks reported, then the
    /// reviewer and the draft's checks.</summary>
    /// <param name="flow">The lane's flow.</param>
    /// <param name="record">The repository's autonomy record, for its switches and protected
    /// paths.</param>
    /// <param name="changedPaths">The paths the change touches, or null when unknown.</param>
    /// <param name="phaseOutcomes">The last outcome each block of the run reported.</param>
    /// <param name="review">The reviewer's answer, or null when none is available.</param>
    public static StandInVerdict Evaluate(
        string? flow,
        AutonomyRecord record,
        IReadOnlyCollection<string>? changedPaths,
        IReadOnlyDictionary<string, string> phaseOutcomes,
        StandInReview? review)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(phaseOutcomes);

        var devbookChanges = record.Switches.DevbookChanges;

        // Even when it touches requirements and invariants alone: local ADR 0094 §26.
        if (!StandInRules.ASwitchSendsTheChangeToThePerson.Check((devbookChanges, flow == "flow-spec")))
        {
            return new(StandInOutcome.ToPerson, "A run on the spec lane waits for the person: the devbook-changes switch is on.");
        }

        var chapter = devbookChanges ? changedPaths?.FirstOrDefault(IsDecisionRecord) : null;
        if (!StandInRules.ASwitchSendsTheChangeToThePerson.Check((devbookChanges, chapter is not null)))
        {
            return new(StandInOutcome.ToPerson, $"The change touches the decision record or devbook chapter '{chapter}', and the devbook-changes switch is on.");
        }

        var protectedAreas = record.Switches.ProtectedAreas;

        if (!StandInRules.AnUnreadableChangeSetGoesToThePerson.Check((protectedAreas, changedPaths)))
        {
            return new(StandInOutcome.ToPerson, "The change set could not be read, so a protected path cannot be ruled out.");
        }

        var hit = protectedAreas ? changedPaths?.FirstOrDefault(path => IsProtected(path, record)) : null;
        if (!StandInRules.ASwitchSendsTheChangeToThePerson.Check((protectedAreas, hit is not null)))
        {
            return new(StandInOutcome.ToPerson, $"The change touches the protected path '{hit}'.");
        }

        var failing = FailingChecks(flow, phaseOutcomes);
        if (!StandInRules.AFailingMergeCheckSendsTheChangeBack.Check(failing))
        {
            return new(StandInOutcome.Revise, "These merge checks did not pass: " + string.Join("; ", failing) + ".");
        }

        if (!StandInRules.WithoutAReviewerTheRunWaits.Check(review))
        {
            return new(StandInOutcome.Wait, "No reviewer on another provider is available, so the run waits for one or for the person.");
        }

        if (review?.ChecksGreen == false)
        {
            return new(StandInOutcome.Revise, "The draft pull request's checks failed, or none ran.", review.Provider, review.Model);
        }

        if (review?.Approved != true)
        {
            return new(StandInOutcome.Revise, review?.Note ?? "The reviewer did not approve the change.", review?.Provider, review?.Model);
        }

        if (review.ChecksGreen is null)
        {
            return new(StandInOutcome.Wait, "The draft pull request's checks have not finished.", review.Provider, review.Model);
        }

        return new(StandInOutcome.Approve, review.Note ?? "The reviewer approved and every merge check passed.", review.Provider, review.Model);
    }

    /// <summary>The run's own merge checks that did not pass: Review, Build &amp; Test, Verify,
    /// Spec Check and the ready check for code; Check Review and the ready check for a
    /// spec — each in words, such as <c>Build &amp; Test reported red</c>.</summary>
    public static IReadOnlyList<string> FailingChecks(string? flow, IReadOnlyDictionary<string, string> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);

        var failing = new List<string>();

        void Require(string phase, string label, params string[] passing)
        {
            if (!outcomes.TryGetValue(phase, out var outcome))
            {
                failing.Add($"{label} has not reported");
            }
            else if (!passing.Contains(outcome, StringComparer.Ordinal))
            {
                failing.Add($"{label} reported {outcome}");
            }
        }

        if (flow == "flow-spec")
        {
            Require("phase-check-review", "Check Review", "passed");
        }
        else
        {
            Require("phase-review", "Review", "clean");
            Require("phase-build-test", "Build & Test", "green");

            // Optional blocks: one the lane left out has nothing to fail.
            if (outcomes.TryGetValue("phase-verify", out var verify) && verify == "failed") failing.Add("Verify reported failed");
            if (outcomes.TryGetValue("phase-spec-check", out var spec) && spec == "drift") failing.Add("Spec Check reported drift");
        }

        Require("ready", "The ready check", "ready");
        return failing;
    }
}
