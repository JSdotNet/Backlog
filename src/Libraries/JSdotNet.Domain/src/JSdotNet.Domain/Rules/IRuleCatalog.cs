namespace JSdotNet.Domain.Rules;

/// <summary>
/// The rules one assembly declares. The <c>JSdotNet.Domain</c> source generator writes one per
/// assembly that declares a rule, and names it in a <see cref="RuleCatalogAttribute"/> on that
/// assembly, so tooling such as the proof kit's coverage gate reads the rules without scanning
/// for them.
/// </summary>
public interface IRuleCatalog
{
    /// <summary>Every rule the assembly declares as a static field or property initialised by <see cref="Rule"/>.</summary>
    IReadOnlyList<RuleDescriptor> Rules { get; }
}
