using System.Reflection;
using System.Runtime.CompilerServices;
using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// Knocks one rule out for the length of a <c>using</c> scope, by writing the rule's private
/// field from here (local ADR 0079 §4): a <see cref="Guard{T}"/> gets a predicate that allows
/// everything, an <see cref="Effect"/> one that makes no change, and either counts how often
/// the rule was reached. The original is restored when the scope is disposed, whatever the
/// body did.
/// </summary>
/// <remarks>
/// A knockout changes the rule for the whole process. <see cref="ProofFactAttribute"/> runs
/// every rule-off case in one collection that never runs in parallel; code that knocks a
/// rule out by hand has to keep the same discipline.
/// </remarks>
/// <example>
/// <code>
/// using (var knockout = RuleKnockout.Disable(TaskRules.StatusLifecycle))
/// {
///     task.ChangeStatus(EntryStatus.Draft); // allowed now
///     Assert.Equal(1, knockout.Evaluations);
/// }
/// </code>
/// </example>
public static class RuleKnockout
{
    private static readonly MethodInfo DisableGuard =
        typeof(RuleKnockout).GetMethod(nameof(Disable), 1, [typeof(Guard<>).MakeGenericType(Type.MakeGenericMethodParameter(0))])
        ?? throw new MissingMethodException(nameof(RuleKnockout), nameof(Disable));

    /// <summary>Knocks a guard out: until the scope is disposed it allows every value, and counts how often it was asked.</summary>
    /// <typeparam name="T">What the guard judges.</typeparam>
    /// <param name="guard">The guard to knock out.</param>
    public static RuleKnockoutScope Disable<T>(Guard<T> guard)
    {
        ArgumentNullException.ThrowIfNull(guard);

        var scope = RuleKnockoutScope.Open(guard, guard.Id);
        ref var predicate = ref GuardFields<T>.Predicate(guard);
        var original = predicate;
        predicate = _ =>
        {
            scope.Evaluated();
            return true;
        };
        scope.Restore = () => GuardFields<T>.Predicate(guard) = original;
        return scope;
    }

    /// <summary>Knocks an effect out: until the scope is disposed it applies no change, and counts how often it was reached.</summary>
    /// <param name="effect">The effect to knock out.</param>
    public static RuleKnockoutScope Disable(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);

        var scope = RuleKnockoutScope.Open(effect, effect.Id);
        ref var applies = ref EffectApplies(effect);
        var original = applies;
        applies = () =>
        {
            scope.Evaluated();
            return false;
        };
        scope.Restore = () => EffectApplies(effect) = original;
        return scope;
    }

    /// <summary>Knocks out a rule held as <see cref="object"/>, as a <see cref="IRuleCatalog"/> lookup returns it.</summary>
    /// <param name="rule">A <see cref="Guard{T}"/> or an <see cref="Effect"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="rule"/> is neither.</exception>
    public static RuleKnockoutScope Disable(object rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (rule is Effect effect)
        {
            return Disable(effect);
        }

        var type = rule.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Guard<>))
        {
            return (RuleKnockoutScope)DisableGuard.MakeGenericMethod(type.GetGenericArguments())
                .Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [rule], culture: null)!;
        }

        throw new ArgumentException($"'{type}' is not a rule: knock out a Guard<T> or an Effect.", nameof(rule));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_applies")]
    private static extern ref Func<bool> EffectApplies(Effect effect);

    // UnsafeAccessor reaches a field of a generic type through a class with the same type parameters.
    private static class GuardFields<T>
    {
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_predicate")]
        public static extern ref Func<T, bool> Predicate(Guard<T> guard);
    }
}

/// <summary>One rule knocked out until this scope is disposed. Returned by <see cref="RuleKnockout"/>.</summary>
public sealed class RuleKnockoutScope : IDisposable
{
    // The rules knocked out right now. A rule is knocked out once at a time: two scopes over one
    // rule would each restore what they found, and disposed out of order leave it knocked out.
    private static readonly HashSet<object> s_active = new(ReferenceEqualityComparer.Instance);

    private readonly object _rule;
    private int _evaluations;
    private int _disposed;

    private RuleKnockoutScope(object rule, string ruleId)
    {
        _rule = rule;
        RuleId = ruleId;
    }

    internal static RuleKnockoutScope Open(object rule, string ruleId)
    {
        lock (s_active)
        {
            if (!s_active.Add(rule))
            {
                throw new InvalidOperationException($"'{ruleId}' is already knocked out: dispose that knockout first.");
            }
        }

        return new RuleKnockoutScope(rule, ruleId);
    }

    /// <summary>The id of the rule knocked out.</summary>
    public string RuleId { get; }

    /// <summary>How often the knocked-out rule was evaluated: a guard asked, or an effect reached.</summary>
    public int Evaluations => Volatile.Read(ref _evaluations);

    internal Action Restore { get; set; } = static () => { };

    internal void Evaluated() => Interlocked.Increment(ref _evaluations);

    /// <summary>Puts the rule back as it was.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Restore();
            lock (s_active)
            {
                s_active.Remove(_rule);
            }
        }
    }
}
