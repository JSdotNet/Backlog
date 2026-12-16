namespace JSdotNet.Domain.Rules;

/// <summary>
/// A named rule that makes a change happen, such as stamping a date on a first transition.
/// Declare one through <see cref="Rule.Effect(string)"/>.
/// </summary>
public sealed class Effect
{
    // Asked once per Apply: whether the rule makes its change. Not readonly and never exposed:
    // the proof kit swaps it from the test assembly to knock the rule out and count how often
    // the rule was reached (local ADR 0079 §4), and shipped code has no other way to reach it.
#pragma warning disable IDE0044 // Make field readonly: the knockout seam must stay writable.
    private Func<bool> _applies = static () => true;
#pragma warning restore IDE0044

    internal Effect(string id) => Id = RuleId.Validate(id);

    /// <summary>The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>.</summary>
    public string Id { get; }

    /// <summary>
    /// Applies the rule's change. Pass a <c>static</c> lambda and hand it what it needs
    /// through <paramref name="state"/> and <paramref name="argument"/>, so the call
    /// captures nothing and allocates no closure.
    /// </summary>
    /// <typeparam name="TState">What the change applies to, usually the aggregate.</typeparam>
    /// <typeparam name="TArg">The input the change needs.</typeparam>
    /// <param name="state">What the change applies to.</param>
    /// <param name="argument">The input the change needs.</param>
    /// <param name="change">The change.</param>
    public void Apply<TState, TArg>(TState state, TArg argument, Action<TState, TArg> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_applies())
        {
            change(state, argument);
        }
    }

    /// <summary>
    /// Applies the rule's change to a value and returns the changed value: what
    /// <paramref name="change"/> returns, or <paramref name="value"/> as it was when the rule
    /// makes no change. Use it where the change replaces a value, such as a record updated
    /// with <c>with</c>, rather than mutating an object. Pass a <c>static</c> lambda, as for
    /// <see cref="Apply{TState, TArg}(TState, TArg, Action{TState, TArg})"/>.
    /// </summary>
    /// <typeparam name="T">The value the change replaces.</typeparam>
    /// <typeparam name="TArg">The input the change needs.</typeparam>
    /// <param name="value">The value before the change.</param>
    /// <param name="argument">The input the change needs.</param>
    /// <param name="change">The change: the value after it.</param>
    /// <returns>The value after the change.</returns>
    public T Apply<T, TArg>(T value, TArg argument, Func<T, TArg, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return _applies() ? change(value, argument) : value;
    }

    /// <inheritdoc />
    public override string ToString() => Id;
}
