using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using JSdotNet.Domain.Results;
using Microsoft.AspNetCore.Components.Forms;

namespace JSdotNet.Domain.Validation.Blazor;

/// <summary>
/// Puts a rule's <see cref="Error"/> on a Blazor <see cref="EditContext"/>, for the error a
/// save returns when the form's own validation let the value through — a path with no form,
/// or validation that never ran (local ADR 0079). The form then shows it the way it shows
/// its own messages.
/// </summary>
public static class ValidationMessageStoreRuleExtensions
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyDictionary<string, string>> s_membersByRule = new();

    extension(ValidationMessageStore store)
    {
        /// <summary>
        /// Adds <paramref name="error"/>'s message to the field of
        /// <paramref name="editContext"/>'s model whose <see cref="RuleValidationAttribute"/>
        /// carries the error's code, or to the model as a whole when no field does, and tells
        /// the form its validation state changed.
        /// </summary>
        /// <param name="editContext">The form's edit context; this store must be one of its own.</param>
        /// <param name="error">The error a save returned.</param>
        /// <returns>The field the message went to.</returns>
        /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
        public FieldIdentifier Add(EditContext editContext, Error error)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(editContext);
            if (error == Error.None)
            {
                throw new ArgumentException("Error.None is no failure to report.", nameof(error));
            }

            var members = s_membersByRule.GetOrAdd(editContext.Model.GetType(), MembersByRule);
            var field = members.TryGetValue(error.Code, out var member)
                ? editContext.Field(member)
                : new FieldIdentifier(editContext.Model, string.Empty);

            store.Add(field, error.Message);
            editContext.NotifyValidationStateChanged();
            return field;
        }
    }

    // A form's members are public properties; the attributes are read once per model type.
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A form model's public properties are what binds it; a trimmed one fails to bind first.")]
    private static Dictionary<string, string> MembersByRule(Type modelType)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            foreach (var rule in property.GetCustomAttributes<RuleValidationAttribute>(inherit: true))
            {
                members.TryAdd(rule.RuleId, property.Name);
            }
        }

        return members;
    }
}
