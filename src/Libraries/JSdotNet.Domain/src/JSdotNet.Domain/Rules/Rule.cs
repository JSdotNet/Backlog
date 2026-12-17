namespace JSdotNet.Domain.Rules;

/// <summary>
/// Declares the named rules an aggregate enforces. Declare each once, as a
/// <c>static readonly</c> field, so a chapter, the rule and its proving test share one id.
/// </summary>
/// <remarks>Decision: local ADR 0079 §3</remarks>
/// <example>
/// <code>
/// public static readonly Guard&lt;(EntryStatus From, EntryStatus To)&gt; StatusLifecycle =
///     Rule.Guard&lt;(EntryStatus From, EntryStatus To)&gt;(
///         "work.task.status-lifecycle",
///         t =&gt; EntryStatusFlow.Allows(t.From, t.To),
///         t =&gt; $"{t.From} cannot move to {t.To}");
///
/// public static readonly Effect FirstInProgressStampsStart =
///     Rule.Effect("work.task.first-in-progress-stamps-start");
/// </code>
/// </example>
public static class Rule
{
    /// <summary>A rule that rejects a change: the value is allowed when <paramref name="predicate"/> holds.</summary>
    /// <typeparam name="T">What the rule judges.</typeparam>
    /// <param name="id">The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case.</param>
    /// <param name="predicate">True when the value is allowed.</param>
    /// <param name="message">The reason a refused value was refused, safe to show to a person.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a rule id.</exception>
    public static Guard<T> Guard<T>(string id, Func<T, bool> predicate, Func<T, string> message) =>
        new(id, predicate, message);

    /// <summary>A rule that rejects a change, with a message that does not depend on the value.</summary>
    /// <typeparam name="T">What the rule judges.</typeparam>
    /// <param name="id">The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case.</param>
    /// <param name="predicate">True when the value is allowed.</param>
    /// <param name="message">The reason a refused value was refused, safe to show to a person.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a rule id.</exception>
    public static Guard<T> Guard<T>(string id, Func<T, bool> predicate, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new(id, predicate, _ => message);
    }

    /// <summary>A rule that makes a change happen.</summary>
    /// <param name="id">The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a rule id.</exception>
    public static Effect Effect(string id) => new(id);
}
