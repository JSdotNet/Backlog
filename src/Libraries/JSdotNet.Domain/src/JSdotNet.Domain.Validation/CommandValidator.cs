using System.Collections.Immutable;
using System.Reflection;
using JSdotNet.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;

namespace JSdotNet.Domain.Validation;

/// <summary>
/// Validates a command before its handler runs, for the handler pipeline to call (local ADR
/// 0079, refactor proposal R24): the command's <c>[ValidatableType]</c> metadata, built by
/// the <c>Microsoft.Extensions.Validation</c> generator, decides; the answer is a
/// <see cref="Result"/> rather than an errors dictionary.
/// </summary>
public static class CommandValidator
{
    /// <summary>
    /// Validates <paramref name="command"/>: <see cref="Ok"/> when it passes, else a
    /// <see cref="Failure"/> holding one <see cref="Error"/> per failing member, in the order
    /// validation reported them. A member a <see cref="RuleValidationAttribute"/> or an
    /// <see cref="AsyncRuleValidationAttribute"/> refused carries the rule's error, its code
    /// the rule id; any other is <see cref="Error.Validation"/> keyed by the member's path.
    /// A type with no validation metadata has nothing to refuse and is <see cref="Ok"/>.
    /// </summary>
    /// <typeparam name="T">The command's type.</typeparam>
    /// <param name="command">The command to validate.</param>
    /// <param name="services">The services <c>AddValidation()</c> registered into; rules that need I/O resolve theirs here.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <exception cref="InvalidOperationException"><paramref name="services"/> has no validation registered.</exception>
    public static async ValueTask<Result> ValidateAsync<T>(T command, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(services);

        var options = services.GetService<IOptions<ValidationOptions>>()?.Value
            ?? throw new InvalidOperationException(
                "No validation is registered: call services.AddValidation() before validating a command.");

        if (!options.TryGetValidatableTypeInfo(command.GetType(), out var typeInfo))
        {
            return Ok.Instance;
        }

        var context = new ValidateContext { ValidationOptions = options, ServiceProvider = services };
        using var scope = RuleFailureCapture.Open();
        await typeInfo.ValidateAsync(command, context, cancellationToken).ConfigureAwait(false);

        if (context.ValidationErrors is not { Count: > 0 } errorsByPath)
        {
            return Ok.Instance;
        }

        var errors = ImmutableArray.CreateBuilder<Error>(errorsByPath.Count);
        foreach (var (path, memberErrors) in errorsByPath)
        {
            errors.Add(RuleErrorOf(scope.Capture, memberErrors, options, services)
                ?? Error.Validation(path, memberErrors[0].ErrorMessage));
        }

        return Failure.Of(errors.MoveToImmutable());
    }

    // The member's rule error: the one whose message validation reported. A localizer that
    // translated a rule reported localizer[rule id] instead, so that translation is looked for
    // next. Failing both, a member's only rule error keeps the only message reported, which
    // can be no other attribute's, or else its own message.
    private static Error? RuleErrorOf(
        RuleFailureCapture capture,
        IReadOnlyList<ValidationError> memberErrors,
        ValidationOptions options,
        IServiceProvider services)
    {
        foreach (var memberError in memberErrors)
        {
            if (capture.TryFind(memberError.Container, memberError.Name, memberError.ErrorMessage, out var error))
            {
                return error;
            }
        }

        var first = memberErrors[0];
        var rules = capture.FindAll(first.Container, first.Name);
        if (rules.Count == 0)
        {
            return null;
        }

        if (LocalizerFor(first.Container, first.Name, options, services) is { } localizer)
        {
            foreach (var rule in rules)
            {
                var translated = localizer[rule.Code];
                if (!translated.ResourceNotFound
                    && memberErrors.Any(memberError => string.Equals(memberError.ErrorMessage, translated.Value, StringComparison.Ordinal)))
                {
                    return rule with { Message = translated.Value };
                }
            }
        }

        if (rules.Count != 1)
        {
            return null;
        }

        return memberErrors.Count == 1 ? rules[0] with { Message = first.ErrorMessage } : rules[0];
    }

    // The localizer validation used for the member: the one ValidationOptions.LocalizerProvider
    // gives for the type that declares it, or none when no IStringLocalizerFactory is registered.
    private static IStringLocalizer? LocalizerFor(object? container, string member, ValidationOptions options, IServiceProvider services)
    {
        if (container is null
            || options.LocalizerProvider is not { } provider
            || services.GetService<IStringLocalizerFactory>() is not { } factory)
        {
            return null;
        }

        return provider(DeclaringType(container.GetType(), member), factory);
    }

    private static Type DeclaringType(Type type, string member)
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetProperty(member, declared) is not null || current.GetField(member, declared) is not null)
            {
                return current;
            }
        }

        return type;
    }
}
