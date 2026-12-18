using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// Whether a task's stored tag carries a roadmap item's slug — the tag half of
/// Roadmap Item Gathering (.devbook/domain/work/domain.md#roadmap-item-gathering).
/// </summary>
/// <remarks>One rule for every reader (the roadmap's rollup, "Open in Tasks", the goal
/// side), so their counts never disagree; in Abstractions so each can reach it.
/// Rule: .devbook/domain/work/domain.invariants.md#invariant-a-plan-tag-matches-with-or-without-its-sigil</remarks>
public static class PlanTagMatch
{
    /// <summary>
    /// A task tagged <c>+slug</c> and one tagged with the bare <c>slug</c> are both gathered
    /// by the item whose tag is <c>slug</c>, and one tagged <c>@slug</c> is not (local ADR
    /// 0079). The rule lifts one leading <c>+</c> off a stored tag before it is compared.
    /// </summary>
    public static readonly Effect APlanTagMatchesWithOrWithoutItsSigil =
        Rule.Effect("work.roadmap-item-gathering.a-plan-tag-matches-with-or-without-its-sigil");

    /// <summary>Whether <paramref name="tag"/>, as an entry stores it, names the item
    /// whose bare slug is <paramref name="slug"/>: <c>+slug</c> or <c>slug</c>, in any
    /// case. Nothing carries a blank slug, and a blank tag carries nothing.</summary>
    public static bool Carries(string? tag, string? slug)
    {
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(slug)) return false;

        return string.Equals(WithoutSigil(tag), slug, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Every slug <paramref name="tags"/>, as an entry stores them, carry by
    /// <see cref="Carries"/>: each tag less one leading <c>+</c>, each once in any case, in
    /// the order the entry lists them; a person tag (<c>@</c>) carries none. What hands the
    /// goal side its tasks names their slugs with this, as the goal side reads no task code
    /// (.devbook/domain/work/domain.goal.md#goal-attachment).
    /// </summary>
    public static IReadOnlyList<string> SlugsCarried(IEnumerable<string?> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        return
        [
            .. tags
                .Where(tag => !string.IsNullOrWhiteSpace(tag) && !tag.StartsWith('@'))
                .Select(tag => WithoutSigil(tag!))
                .Where(slug => !string.IsNullOrWhiteSpace(slug))
                .Distinct(StringComparer.OrdinalIgnoreCase)
        ];
    }

    private static string WithoutSigil(string tag)
    {
        return APlanTagMatchesWithOrWithoutItsSigil.Apply(tag, 0, static (held, _) =>
            held.StartsWith('+') ? held[1..] : held);
    }
}
