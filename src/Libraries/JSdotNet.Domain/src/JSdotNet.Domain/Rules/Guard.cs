using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Rules;

/// <summary>
/// A named rule that rejects a change. Aggregate behaviour calls <see cref="Enforce"/> and
/// returns its error; a caller that only reads, such as a form, calls <see cref="Check"/>.
/// Declare one through <see cref="Rule.Guard{T}(string, Func{T, bool}, Func{T, string})"/>.
/// </summary>
/// <typeparam name="T">What the rule judges.</typeparam>
public sealed class Guard<T>
{
    // The one place the rule's check lives. Not readonly and never exposed: the proof kit
    // swaps it from the test assembly to knock the rule out (local ADR 0079 §4), and
    // shipped code has no other way to reach it.
#pragma warning disable IDE0044 // Make field readonly: the knockout seam must stay writable.
    private Func<T, bool> _predicate;
#pragma warning restore IDE0044

    private readonly Func<T, string> _message;

    internal Guard(string id, Func<T, bool> predicate, Func<T, string> message)
    {
        Id = RuleId.Validate(id);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(message);
        _predicate = predicate;
        _message = message;
    }

    /// <summary>The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>; a violation's error code.</summary>
    public string Id { get; }

    /// <summary>Whether the rule allows <paramref name="value"/>, for callers that only read.</summary>
    /// <param name="value">What the rule judges.</param>
    public bool Check(T value) => _predicate(value);

    /// <summary>
    /// Enforces the rule: <see cref="Ok"/> when it allows <paramref name="value"/>, else a
    /// validation <see cref="Error"/> whose code is <see cref="Id"/>.
    /// </summary>
    /// <param name="value">What the rule judges.</param>
    public Result Enforce(T value) =>
        _predicate(value) ? Result.Success() : Result.Failure(Error.Validation(Id, _message(value)));

    /// <inheritdoc />
    public override string ToString() => Id;
}
