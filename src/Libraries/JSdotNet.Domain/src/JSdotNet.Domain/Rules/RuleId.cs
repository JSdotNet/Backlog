using System.Text.RegularExpressions;

namespace JSdotNet.Domain.Rules;

/// <summary>The shape every rule id takes: <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>, each part kebab case.</summary>
internal static partial class RuleId
{
    /// <summary>Returns <paramref name="id"/> when it is a rule id, and throws otherwise.</summary>
    public static string Validate(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Shape().IsMatch(id)
            ? id
            : throw new ArgumentException(
                $"'{id}' is not a rule id: write <context>.<aggregate>.<rule>, each part kebab case, as work.task.status-lifecycle.",
                nameof(id));
    }

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?:\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*){2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}
