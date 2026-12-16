using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;

namespace JSdotNet.Validation;

/// <summary>
/// A <see cref="ValidationResult"/> made from a rule's <see cref="Error"/>, which it keeps,
/// so <c>ToError()</c> hands back the very error it was made from.
/// </summary>
internal sealed class RuleValidationResult(Error error, IEnumerable<string>? memberNames)
    : ValidationResult(error.Message, memberNames)
{
    /// <summary>The error the result was made from.</summary>
    public Error Error { get; } = error;
}
