using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Validation;

/// <summary>
/// A validation attribute that is a named rule: it carries the rule id and fails with the
/// rule's own <see cref="Error"/>, so a form says what the aggregate would say before the
/// aggregate is touched (local ADR 0079). <see cref="ValidationAttribute.ErrorMessage"/> is
/// the rule id, the key an <c>IStringLocalizer</c> looks a translated message up by; with no
/// translation the message is the rule's own.
/// </summary>
/// <remarks>
/// Derive from <see cref="RuleAttribute{TAdapter}"/> rather than from this, unless the rule
/// needs a check no <see cref="RuleAdapter"/> can make.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public abstract class RuleValidationAttribute : ValidationAttribute
{
    /// <param name="ruleId">The id of the rule this attribute surfaces, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>.</param>
    protected RuleValidationAttribute(string ruleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        RuleId = ruleId;
        ErrorMessage = ruleId;
    }

    /// <summary>The id of the rule this attribute surfaces; also its <see cref="ValidationAttribute.ErrorMessage"/>.</summary>
    public string RuleId { get; }

    /// <inheritdoc />
    public override bool RequiresValidationContext => true;

    /// <summary>
    /// The rule's verdict on <paramref name="value"/>: <see langword="null"/> when it allows
    /// it, else the <see cref="Error"/> the rule refuses it with.
    /// </summary>
    /// <param name="value">The member's value.</param>
    /// <param name="validationContext">The member and the object that holds it.</param>
    protected abstract Error? Check(object? value, ValidationContext validationContext);

    /// <inheritdoc />
    protected sealed override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        ArgumentNullException.ThrowIfNull(validationContext);
        if (Check(value, validationContext) is not { } refused)
        {
            return ValidationResult.Success;
        }

        // The code is the rule id on every path, whatever code the check returned.
        var error = refused with { Code = RuleId };
        RuleFailureCapture.Record(validationContext.ObjectInstance, validationContext.MemberName, error);
        return error.ToValidationResult(validationContext.MemberName);
    }
}

/// <summary>
/// A validation attribute that is a named rule needing I/O — a lookup, a uniqueness check —
/// which no aggregate rule may hold. It carries the rule id and fails with the rule's
/// <see cref="Error"/> as <see cref="RuleValidationAttribute"/> does. Async validators run in
/// parallel in no guaranteed order, so one may not depend on another having run.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public abstract class AsyncRuleValidationAttribute : AsyncValidationAttribute
{
    /// <param name="ruleId">The id of the rule this attribute surfaces, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>.</param>
    protected AsyncRuleValidationAttribute(string ruleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        RuleId = ruleId;
        ErrorMessage = ruleId;
    }

    /// <summary>The id of the rule this attribute surfaces; also its <see cref="ValidationAttribute.ErrorMessage"/>.</summary>
    public string RuleId { get; }

    /// <inheritdoc />
    public override bool RequiresValidationContext => true;

    /// <summary>
    /// The rule's verdict on <paramref name="value"/>: <see langword="null"/> when it allows
    /// it, else the <see cref="Error"/> the rule refuses it with.
    /// </summary>
    /// <param name="value">The member's value.</param>
    /// <param name="validationContext">The member, the object that holds it and the services.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    protected abstract ValueTask<Error?> CheckAsync(object? value, ValidationContext validationContext, CancellationToken cancellationToken);

    /// <summary>
    /// Refuses to answer synchronously: the rule needs I/O, and an answer made up here would
    /// either block on it or let the value through unchecked. Validate the model asynchronously.
    /// </summary>
    /// <exception cref="InvalidOperationException">Always.</exception>
    protected sealed override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        throw new InvalidOperationException(
            $"'{RuleId}' needs I/O and is checked only by asynchronous validation: call ValidateAsync rather than Validate.");

    /// <inheritdoc />
    protected sealed override async Task<ValidationResult?> IsValidAsync(
        object? value,
        ValidationContext validationContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validationContext);

        // Read before the await: a validation run may move the context on to another member.
        var container = validationContext.ObjectInstance;
        var memberName = validationContext.MemberName;
        if (await CheckAsync(value, validationContext, cancellationToken).ConfigureAwait(false) is not { } refused)
        {
            return ValidationResult.Success;
        }

        // The code is the rule id on every path, whatever code the check returned.
        var error = refused with { Code = RuleId };
        RuleFailureCapture.Record(container, memberName, error);
        return error.ToValidationResult(memberName);
    }
}
