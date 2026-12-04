namespace JSdotNet.Domain.Rules;

/// <summary>
/// A named rule that makes a change happen, such as stamping a date on a first transition.
/// Declare one through <see cref="Rule.Effect(string)"/>.
/// </summary>
public sealed class Effect
{
    // Whether the rule runs. Not readonly and never exposed: the proof kit clears it from
    // the test assembly to knock the rule out (local ADR 0079 §4), and shipped code has no
    // other way to reach it.
#pragma warning disable IDE0044 // Make field readonly: the knockout seam must stay writable.
    private bool _enabled = true;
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
        if (_enabled)
        {
            change(state, argument);
        }
    }

    /// <inheritdoc />
    public override string ToString() => Id;
}
