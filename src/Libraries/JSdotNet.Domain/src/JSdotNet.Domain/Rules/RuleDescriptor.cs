namespace JSdotNet.Domain.Rules;

/// <summary>
/// One rule an assembly declares, as its generated <see cref="IRuleCatalog"/> lists it: the
/// rule id, and the static field or property of <paramref name="DeclaringType"/> that holds the rule.
/// </summary>
/// <param name="Id">The rule id, <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>.</param>
/// <param name="DeclaringType">The type that declares the rule.</param>
/// <param name="Member">The name of the static field or property that holds the rule.</param>
public sealed record RuleDescriptor(string Id, Type DeclaringType, string Member);
