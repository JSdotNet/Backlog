using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.Validation;

/// <summary>
/// Puts a guard on a form or command member: the <typeparamref name="TAdapter"/> maps the
/// model onto the guard's input and asks the guard, so the form shows the aggregate's own
/// rule with no second copy of its logic (local ADR 0079).
/// </summary>
/// <typeparam name="TAdapter">The adapter from the model to the guard.</typeparam>
/// <example>
/// <code>
/// [ValidatableType]
/// public sealed class BookingForm
/// {
///     [Rule&lt;StayIsANightOrMoreOnForm&gt;]
///     public int? Nights { get; set; }
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class RuleAttribute<TAdapter> : RuleValidationAttribute
    where TAdapter : RuleAdapter, new()
{
    private static readonly TAdapter s_adapter = new();

    /// <summary>Surfaces the rule <typeparamref name="TAdapter"/> asks.</summary>
    public RuleAttribute()
        : base(s_adapter.RuleId)
    {
    }

    /// <inheritdoc />
    protected override Error? Check(object? value, ValidationContext validationContext) =>
        s_adapter.Check(value, validationContext.ObjectInstance);
}

/// <summary>
/// Maps a form or command onto a guard's input and asks the guard. Derive from
/// <see cref="RuleAdapter{TModel, TInput}"/>; a <see cref="RuleAttribute{TAdapter}"/> names
/// the adapter.
/// </summary>
public abstract class RuleAdapter
{
    /// <summary>The id of the rule the adapter asks.</summary>
    public abstract string RuleId { get; }

    /// <summary>
    /// The rule's verdict on the member's <paramref name="value"/> on
    /// <paramref name="model"/>: <see langword="null"/> when it allows it, else the
    /// <see cref="Error"/> the rule refuses it with.
    /// </summary>
    /// <param name="value">The member's value.</param>
    /// <param name="model">The object that holds the member.</param>
    public abstract Error? Check(object? value, object model);
}

/// <summary>
/// Maps a <typeparamref name="TModel"/> onto the input of a <see cref="Guard{T}"/> of
/// <typeparamref name="TInput"/> and asks the guard.
/// </summary>
/// <typeparam name="TModel">The form or command the member sits on.</typeparam>
/// <typeparam name="TInput">What the guard judges.</typeparam>
/// <example>
/// <code>
/// public sealed class StayIsANightOrMoreOnForm : RuleAdapter&lt;BookingForm, int&gt;
/// {
///     protected override Guard&lt;int&gt; Guard =&gt; BookingRules.StayIsANightOrMore;
///
///     protected override bool TryMap(BookingForm form, out int nights)
///     {
///         nights = form.Nights.GetValueOrDefault();
///         return form.Nights is not null;
///     }
/// }
/// </code>
/// </example>
public abstract class RuleAdapter<TModel, TInput> : RuleAdapter
{
    /// <summary>The guard the adapter asks.</summary>
    protected abstract Guard<TInput> Guard { get; }

    /// <inheritdoc />
    public sealed override string RuleId => Guard.Id;

    /// <summary>
    /// The guard's input for <paramref name="model"/>, or <see langword="false"/> when the
    /// model holds nothing for the guard to judge yet — an empty field is another rule's
    /// business, such as <see cref="RequiredAttribute"/>'s.
    /// </summary>
    /// <param name="model">The form or command.</param>
    /// <param name="input">The guard's input.</param>
    protected abstract bool TryMap(TModel model, out TInput input);

    /// <inheritdoc />
    public sealed override Error? Check(object? value, object model)
    {
        if (model is not TModel typed)
        {
            throw new ArgumentException(
                $"{GetType().Name} reads a {typeof(TModel).Name}, not a {model?.GetType().Name ?? "null"}.",
                nameof(model));
        }

        if (!TryMap(typed, out var input))
        {
            return null;
        }

        // Enforce is Check plus the rule's own message: the one call a knockout counts.
        return Guard.Enforce(input) switch
        {
            Ok => null,
            Failure { Error: var error } => error,
        };
    }
}
