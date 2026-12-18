using System.Reflection;
using JSdotNet.Domain.Rules;
using JSdotNet.Results;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// Reads the <see cref="IRuleCatalog"/> the <c>JSdotNet.Domain</c> source generator writes into
/// each assembly that declares rules, and finds a rule by its id.
/// </summary>
public static class RuleCatalogs
{
    private static readonly string?[] LibraryAssemblyNames =
        [typeof(Rule).Assembly.GetName().Name, typeof(Result).Assembly.GetName().Name];

    /// <summary>
    /// The rules <paramref name="assembly"/> declares, or <see langword="null"/> when it carries
    /// no catalog: it declares no rule, or the generator did not run over it.
    /// </summary>
    /// <param name="assembly">The assembly that declares the rules.</param>
    public static IReadOnlyList<RuleDescriptor>? Read(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return assembly.GetCustomAttribute<RuleCatalogAttribute>() is { } attribute
            && Activator.CreateInstance(attribute.CatalogType, nonPublic: true) is IRuleCatalog catalog
                ? catalog.Rules
                : null;
    }

    /// <summary>The rule a descriptor names: the value of its static field or property.</summary>
    /// <param name="descriptor">A rule from a catalog.</param>
    /// <exception cref="InvalidOperationException">The member is gone or holds no rule.</exception>
    public static object Resolve(RuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var type = descriptor.DeclaringType;

        return (type.GetField(descriptor.Member, Static)?.GetValue(null) ?? type.GetProperty(descriptor.Member, Static)?.GetValue(null))
            ?? throw new InvalidOperationException(
                $"Rule '{descriptor.Id}' should be the static member {type}.{descriptor.Member}, but it holds no rule.");
    }

    /// <summary>
    /// Finds the rule with <paramref name="ruleId"/> among the catalogs of
    /// <paramref name="testAssembly"/> and of every assembly it references that builds on
    /// <c>JSdotNet.Domain</c> or <c>JSdotNet.Results</c>, directly or through another such assembly.
    /// </summary>
    /// <param name="ruleId">The rule id.</param>
    /// <param name="testAssembly">The assembly whose test proves the rule.</param>
    /// <returns>The rule, or <see langword="null"/> when no catalog declares it.</returns>
    public static object? Find(string ruleId, Assembly testAssembly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        ArgumentNullException.ThrowIfNull(testAssembly);

        foreach (var assembly in DomainAssemblies(testAssembly))
        {
            if (Read(assembly)?.FirstOrDefault(rule => rule.Id == ruleId) is { } descriptor)
            {
                return Resolve(descriptor);
            }
        }

        return null;
    }

    private static IEnumerable<Assembly> DomainAssemblies(Assembly start)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { start.FullName! };
        var queue = new Queue<Assembly>([start]);

        while (queue.TryDequeue(out var assembly))
        {
            yield return assembly;

            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (LibraryAssemblyNames.Contains(reference.Name) || !seen.Add(reference.FullName))
                {
                    continue;
                }

                Assembly loaded;
                try
                {
                    loaded = Assembly.Load(reference);
                }
                catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    continue;
                }

                // Only an assembly that builds on JSdotNet.Domain can declare a rule, but one that
                // uses nothing but Result, as an endpoint does, can lead to it.
                if (loaded.GetReferencedAssemblies().Any(name => LibraryAssemblyNames.Contains(name.Name)))
                {
                    queue.Enqueue(loaded);
                }
            }
        }
    }
}
