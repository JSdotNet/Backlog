namespace Backlog.Modules.Insights.Contracts;

/// <summary>What the Insights use cases share.</summary>
public static class InsightsUseCases
{
    /// <summary>
    /// Why an Insights command begins no unit of work (local ADR 0086 §5): Insights owns no data, and
    /// what a refresh changes is the derivation's own in-memory cache in front of the providers. It
    /// writes nothing to <c>backlog.db</c>, so no transaction holds it.
    /// </summary>
    public const string ACacheOfItsOwn =
        "An Insights refresh drops the derivation's own in-memory cache in front of the providers; Insights owns no data and writes nothing to backlog.db, so no transaction holds it.";
}
