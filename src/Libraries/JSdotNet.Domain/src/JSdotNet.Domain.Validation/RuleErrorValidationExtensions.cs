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
        /// so a form puts the message next to that field.
        /// </summary>
        /// <param name="memberName">The member the error is about, or null for the whole model.</param>
        /// <exception cref="ArgumentException">The error is <see cref="Error.None"/>.</exception>
        public ValidationResult ToValidationResult(string? memberName)
        {
            if (error == Error.None)
            {
                throw new ArgumentException("Error.None is no failure to report.", nameof(error));
            }

            return memberName is null
                ? new ValidationResult(error.Message)
                : new ValidationResult(error.Message, [memberName]);
        }
    }

    extension(Result result)
    {
        /// <summary>
        /// The result as the errors dictionary a validation problem holds: empty when it
        /// succeeded, else the error's message under <paramref name="memberName"/>, or under
        /// its code — the rule id — when no member is named.
        /// </summary>
        /// <param name="memberName">The member the error is about, or null to key it by its code.</param>
        public IDictionary<string, string[]> ToValidationProblem(string? memberName = null) =>
            result switch
            {
                Ok => new Dictionary<string, string[]>(StringComparer.Ordinal),
                Error error => new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    [memberName ?? error.Code] = [error.Message],
                },
            };
    }
}
