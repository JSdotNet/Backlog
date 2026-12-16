using System.Runtime.CompilerServices;
using Xunit;
using Xunit.v3;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// Marks a test that proves one rule. It runs as two cases: <c>[rule on]</c>, the test as
/// written, and <c>[proof: rule off]</c>, which runs it again with the rule knocked out and
/// passes only when the verdict is <see cref="ProofVerdict.Proven"/>. Both carry the trait
/// <c>proves</c> set to the rule id.
/// </summary>
/// <param name="ruleId">The id of the rule the test proves, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>.</param>
/// <param name="sourceFilePath">Filled in by the compiler.</param>
/// <param name="sourceLineNumber">Filled in by the compiler.</param>
/// <example>
/// <code>
/// [ProofFact("work.task.status-lifecycle")]
/// public void Should_RefuseTheMove_When_DoneGoesBackToDraft()
/// {
///     var task = Tasks.InStatus(EntryStatus.Done);
///
///     var result = task.ChangeStatus(EntryStatus.Draft);
///
///     Assert.True(result is Failure { Error: { Code: "work.task.status-lifecycle" } });
///     Assert.Equal(EntryStatus.Done, task.Status);
/// }
/// </code>
/// </example>
[XunitTestCaseDiscoverer(typeof(ProofFactDiscoverer))]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ProofFactAttribute(
    string ruleId,
    [CallerFilePath] string? sourceFilePath = null,
    [CallerLineNumber] int sourceLineNumber = -1) : FactAttribute(sourceFilePath, sourceLineNumber)
{
    /// <summary>The trait every case of a proving test carries, set to the rule id.</summary>
    public const string Trait = "proves";

    /// <summary>The id of the rule the test proves.</summary>
    public string RuleId { get; } = ruleId;

    /// <summary>
    /// The <c>RuleAdapter</c> the test drives, when it proves the rule at a form's
    /// <c>[Rule&lt;TAdapter&gt;]</c> rather than at the aggregate. The knockout still disables the
    /// rule's guard, so the proof fails while the adapter asks it and passes — VACUOUS — once
    /// the adapter stops asking. The rule-off case checks that the adapter asks
    /// <see cref="RuleId"/>, and <see cref="RuleCoverageGate"/> counts the proof for the adapter
    /// as well as for the rule.
    /// </summary>
    /// <example>
    /// <code>
    /// [ProofFact("sample.booking.stay-is-a-night-or-more", Adapter = typeof(StayIsANightOrMoreOnForm))]
    /// </code>
    /// </example>
    public Type? Adapter { get; set; }
}
