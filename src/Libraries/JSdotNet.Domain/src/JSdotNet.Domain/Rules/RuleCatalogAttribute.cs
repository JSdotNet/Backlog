namespace JSdotNet.Domain.Rules;

/// <summary>
/// Names the generated <see cref="IRuleCatalog"/> of the assembly it decorates. Written by the
/// <c>JSdotNet.Domain</c> source generator; not meant to be applied by hand.
/// </summary>
/// <param name="catalogType">The generated catalog: a class with a public parameterless constructor that implements <see cref="IRuleCatalog"/>.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class RuleCatalogAttribute(Type catalogType) : Attribute
{
    /// <summary>The generated catalog type.</summary>
    public Type CatalogType { get; } = catalogType;
}
