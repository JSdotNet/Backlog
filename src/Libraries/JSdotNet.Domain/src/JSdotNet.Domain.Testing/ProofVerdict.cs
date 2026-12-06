namespace JSdotNet.Domain.Testing;

/// <summary>What a rule-off case concluded about the rule its test proves (local ADR 0079 §4).</summary>
public enum ProofVerdict
{
    /// <summary>The test passes with the rule on and fails on an assertion with it off, and the rule was evaluated: the test depends on the rule.</summary>
    Proven,

    /// <summary>The test passes with the rule off too: it never depends on the rule.</summary>
    Vacuous,

    /// <summary>The test fails with the rule on: an ordinary red test, which proves nothing.</summary>
    Broken,

    /// <summary>The test fails with the rule off, but the rule was never evaluated: it fails for another reason, or the code it drives does not enforce the rule.</summary>
    Miswired,

    /// <summary>The test fails with the rule off on an unexpected exception, not an assertion: the failure is no proof.</summary>
    Inconclusive,
}

/// <summary>How one run of a test ended.</summary>
public enum ProofRunOutcome
{
    /// <summary>The test passed.</summary>
    Passed,

    /// <summary>The test failed on an assertion.</summary>
    FailedOnAssertion,

    /// <summary>The test failed on an exception that is not an assertion, or timed out.</summary>
    FailedOnException,

    /// <summary>The test did not run: skipped or not run.</summary>
    DidNotRun,
}

/// <summary>Reaches a <see cref="ProofVerdict"/> from the two runs of a proving test, and words it.</summary>
public static class ProofJudge
{
    /// <summary>The verdict for one rule-off case.</summary>
    /// <param name="ruleOn">How the test ended with the rule on.</param>
    /// <param name="ruleOff">How it ended with the rule knocked out.</param>
    /// <param name="evaluations">How often the knocked-out rule was evaluated; <see langword="null"/> when the rule cannot count, as an effect.</param>
    public static ProofVerdict Judge(ProofRunOutcome ruleOn, ProofRunOutcome ruleOff, int? evaluations) =>
        (ruleOn, ruleOff) switch
        {
            (not ProofRunOutcome.Passed, _) => ProofVerdict.Broken,
            (_, ProofRunOutcome.Passed) => ProofVerdict.Vacuous,
            _ when evaluations == 0 => ProofVerdict.Miswired,
            (_, ProofRunOutcome.FailedOnAssertion) => ProofVerdict.Proven,
            _ => ProofVerdict.Inconclusive,
        };

    /// <summary>The result message a rule-off case reports: the verdict in capitals, then what it means.</summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="ruleId">The rule the test proves.</param>
    /// <param name="evaluations">How often the knocked-out rule was evaluated, when it can count.</param>
    /// <param name="failure">The failure the verdict rests on, as <c>Type: message</c>, when one does.</param>
    public static string Describe(ProofVerdict verdict, string ruleId, int? evaluations, string? failure)
    {
        var message = verdict switch
        {
            ProofVerdict.Proven =>
                $"PROVEN: the test fails on an assertion with {ruleId} off{Counted(evaluations)}, and passes with it on.",
            ProofVerdict.Vacuous =>
                $"VACUOUS: the test passed with {ruleId} off, so it does not depend on the rule. Drive the behaviour the rule guards and assert on what the rule prevents or causes.",
            ProofVerdict.Broken =>
                $"BROKEN: the test fails with {ruleId} on, so it proves nothing until it passes.",
            ProofVerdict.Miswired =>
                $"MISWIRED: the test failed with {ruleId} off, but the rule was never evaluated: the test fails for another reason, or the code it drives does not enforce {ruleId}.",
            ProofVerdict.Inconclusive =>
                $"INCONCLUSIVE: with {ruleId} off the test failed on an unexpected exception, not on an assertion. Assert on the outcome the rule decides.",
            _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, null),
        };

        return failure is null || verdict is ProofVerdict.Proven or ProofVerdict.Vacuous
            ? message
            : message + Environment.NewLine + "The failure: " + failure;
    }

    private static string Counted(int? evaluations) => evaluations switch
    {
        null => string.Empty,
        1 => " (evaluated once)",
        _ => $" (evaluated {evaluations} times)",
    };
}
