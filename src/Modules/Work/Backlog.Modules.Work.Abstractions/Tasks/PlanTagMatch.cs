using System.Runtime.CompilerServices;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// Whether a task's stored tag carries a roadmap item's slug — the tag half of
/// Roadmap Item Gathering (<c>.devbook/domain/work/domain.md#roadmap-item-gathering</c>).
/// <para>
/// One rule with two readers. The roadmap's rollup counts an item's work by it, and the
/// Tasks list's "Open in Tasks" lists that work by it; while each kept its own copy, the
/// roadmap counted entries the list could not find, and the list under a bar read
/// "Nothing matches these filters" beside a bar that said it had tasks.
/// </para>
/// <para>
/// A plan tag is stored as <c>+slug</c>, and an entry filed before the sigil existed
/// carries the bare <c>slug</c>; both carry it, or every entry already on disk would drop
/// off its item the day the sigil arrived (<c>.devbook/arc42/adr/0013</c>). What must not carry it is a person:
/// <c>@release-q4</c> names somebody, and only one leading <c>+</c> is lifted before the
/// compare, so it stays a mismatch.
/// </para>
/// <para>
/// In Abstractions because both readers can reach it there: the plan side's rollup
/// builder, which already takes its entries as Abstractions' <c>TaskDto</c>, and the
/// Tasks list directly. The
/// plan side does not need it — it holds the slug, not the entries.
/// </para>
/// </summary>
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
    /// the order the entry lists them. A person tag carries none — no item's slug starts
    /// with <c>@</c> — so <c>Carries(tag, slug)</c> holds exactly when the slug is here.
    /// <para>
    /// The third reader of the rule: a goal's attached plan counts what the roadmap item
    /// of that tag gathers (<c>.devbook/domain/work/domain.goal.md#goal-attachment</c>).
    /// The goal side reads no task code, so whoever hands it its tasks — the desktop's
    /// task source, the Goals view's candidates, the phone's task fold — names the slugs
    /// with this, and the goal side compares slugs alone. While it read only <c>+slug</c>, a
    /// goal counted <c>0/0</c> for an item whose bar listed an entry tagged <c>#slug</c>.
    /// </para>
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
        var bare = new StrongBox<string>(tag);
        APlanTagMatchesWithOrWithoutItsSigil.Apply(bare, 0, static (held, _) =>
        {
            if (held.Value!.StartsWith('+')) held.Value = held.Value[1..];
        });
        return bare.Value!;
    }
}
