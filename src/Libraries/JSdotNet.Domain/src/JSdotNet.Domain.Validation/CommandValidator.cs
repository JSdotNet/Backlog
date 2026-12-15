using System.Collections.Immutable;
using JSdotNet.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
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
            errors.Add(RuleErrorOf(scope.Capture, memberErrors)
                ?? Error.Validation(path, memberErrors[0].ErrorMessage));
        }

        return Failure.Of(errors.MoveToImmutable());
    }

    // The member's rule error: the one whose message validation reported; failing that — a
    // localizer translated it — the member's only rule error, with the first message reported.
    private static Error? RuleErrorOf(RuleFailureCapture capture, IReadOnlyList<ValidationError> memberErrors)
    {
        foreach (var memberError in memberErrors)
        {
            if (capture.TryFind(memberError.Container, memberError.Name, memberError.ErrorMessage, out var error))
            {
                return error;
            }
        }

        var first = memberErrors[0];
        return capture.TryFind(first.Container, first.Name, message: null, out var only)
            ? only with { Message = first.ErrorMessage }
            : null;
    }
}
