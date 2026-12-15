using System.Reflection;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// Finds the <c>RuleAdapter</c>s of <c>JSdotNet.Domain.Validation</c> — what a
/// <c>[Rule&lt;TAdapter&gt;]</c> asks — and the rule each one asks. They are recognised by their
/// base type's name, so the proof kit takes no dependency on the validation package.
/// </summary>
public static class RuleAdapters
{
    /// <summary>The full name of the base every adapter derives from.</summary>
    public const string AdapterBaseTypeName = "JSdotNet.Domain.Validation.RuleAdapter";

    /// <summary>Whether <paramref name="type"/> derives from <c>RuleAdapter</c>.</summary>
    /// <param name="type">Any type.</param>
    public static bool IsAdapter(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.FullName == AdapterBaseTypeName)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The concrete adapters <paramref name="assembly"/> declares, public or not, in full-name
    /// order. An open generic adapter is left out: a <c>[Rule&lt;TAdapter&gt;]</c> can only name a
    /// closed one, and that is the one to prove.
    /// </summary>
    /// <param name="assembly">The assembly that holds the forms and their adapters.</param>
    public static IReadOnlyList<Type> Declared(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            // A type whose dependency the test host cannot load is no adapter the forms can use.
            types = [.. exception.Types.OfType<Type>()];
        }

        return [.. types.Where(IsConcreteAdapter).OrderBy(type => type.FullName, StringComparer.Ordinal)];
    }

    /// <summary>The id of the rule <paramref name="adapter"/> asks, read from a new instance's <c>RuleId</c>, as a <c>[Rule&lt;TAdapter&gt;]</c> reads it.</summary>
    /// <param name="adapter">A concrete adapter type with a public parameterless constructor.</param>
    /// <exception cref="ArgumentException"><paramref name="adapter"/> is no <c>RuleAdapter</c>.</exception>
    /// <exception cref="InvalidOperationException">The adapter cannot be made, or names no rule.</exception>
    public static string RuleIdOf(Type adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        if (!IsConcreteAdapter(adapter))
        {
            throw new ArgumentException($"'{adapter}' is not a concrete {AdapterBaseTypeName}.", nameof(adapter));
        }

        object instance;
        try
        {
            // Public only: [Rule<TAdapter>] demands new().
            instance = Activator.CreateInstance(adapter)!;
        }
        catch (Exception exception) when (exception is TargetInvocationException or MemberAccessException)
        {
            throw new InvalidOperationException(
                $"{adapter.Name} could not be made as a [Rule<{adapter.Name}>] makes it: {exception.GetBaseException().Message}", exception);
        }

        try
        {
            // The most derived RuleId, as the attribute's call through the base type reads it.
            var ruleId = adapter.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.Name == "RuleId" && property.PropertyType == typeof(string))
                .OrderByDescending(property => Depth(property.DeclaringType!))
                .FirstOrDefault()?
                .GetValue(instance) as string;

            return ruleId ?? throw new InvalidOperationException($"{adapter.Name} names no rule.");
        }
        catch (TargetInvocationException exception)
        {
            throw new InvalidOperationException(
                $"{adapter.Name} could not say which rule it asks: {exception.GetBaseException().Message}", exception);
        }
    }

    private static bool IsConcreteAdapter(Type type) =>
        type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && IsAdapter(type);

    private static int Depth(Type type)
    {
        var depth = 0;
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            depth++;
        }

        return depth;
    }
}
