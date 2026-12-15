using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Validation;

/// <summary>
/// Turns a rule's <see cref="Error"/> into the shapes validation speaks, so a caller sees one
/// error format whichever layer caught it: the attribute before the save, or the aggregate
/// during it (local ADR 0079).
/// </summary>
public static class RuleErrorValidationExtensions
{
    extension(Error error)
    {
        /// <summary>
        /// The error as a <see cref="ValidationResult"/> carrying <paramref name="memberName"/>,
        /// so a form puts the message next to that field; <c>ToError()</c> turns it back.
        /// </summary>
        /// <param name="memberName">The member the error is about, or null for the whole model.</param>
        /// <exception cref="ArgumentException">The error is <see cref="Error.None"/>.</exception>
        public ValidationResult ToValidationResult(string? memberName)
        {
            if (error == Error.None)
            {
                throw new ArgumentException("Error.None is no failure to report.", nameof(error));
            }

            return new RuleValidationResult(error, memberName is null ? null : [memberName]);
        }
    }

    extension(ValidationResult result)
    {
        /// <summary>
        /// The result as an <see cref="Error"/>, the reverse of <c>ToValidationResult</c>: a
        /// result made from a rule's error gives that error back, code and type included; any
        /// other is <see cref="Error.Validation"/> keyed by its first member name — or by the
        /// empty string, the key of an error about the whole model — with its message.
        /// </summary>
        public Error ToError()
        {
            ArgumentNullException.ThrowIfNull(result);
            return result is RuleValidationResult rule
                ? rule.Error
                : Error.Validation(result.MemberNames.FirstOrDefault() ?? string.Empty, result.ErrorMessage ?? string.Empty);
        }
    }

    extension(Result result)
    {
        /// <summary>
        /// The result as the errors dictionary a validation problem holds: empty when it
        /// succeeded, else every error's message under <paramref name="memberName"/>, or each
        /// under its own code — the rule id — when no member is named.
        /// </summary>
        /// <param name="memberName">The member the error is about, or null to key it by its code.</param>
        public IDictionary<string, string[]> ToValidationProblem(string? memberName = null) =>
            result switch
            {
                Ok => new Dictionary<string, string[]>(StringComparer.Ordinal),
                Failure failure => failure.Errors
                    .GroupBy(error => memberName ?? error.Code, StringComparer.Ordinal)
                    .ToDictionary(
                        errors => errors.Key,
                        errors => errors.Select(error => error.Message).ToArray(),
                        StringComparer.Ordinal),
            };
    }
}
