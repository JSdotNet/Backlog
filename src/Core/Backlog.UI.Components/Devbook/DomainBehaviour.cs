using System.Globalization;

namespace Backlog.UI.Components.Devbook;

/// <summary>The three places the Behaviour view reads its one graph from.</summary>
public enum DomainBehaviourRoot
{
    Features,
    Requirements,
    Journeys
}

/// <summary>
/// How far a requirement's proof reached, on the Behaviour view's ladder, weakest first:
/// no test, failed, unit only, linked, passed, proven. A test that ran and did not pass
/// reads failed; one linked only at the unit level where the file expects a seam or
/// above reads unit only, whatever its result, because it proves the wrong thing.
/// </summary>
public enum DomainBehaviourRung
{
    NoTest,
    Failed,
    UnitOnly,
    Linked,
    Passed,
    Proven
}

/// <summary>Where the view's proof was read from, as its source line says.</summary>
public enum DomainBehaviourSource
{
    /// <summary>The trace table on the evidence ref, <c>evidence/main</c>.</summary>
    Evidence,

    /// <summary>No trace: the journey runs committed beside <c>scenarios.md</c>.</summary>
    Committed,

    /// <summary>No trace and no run: marks stop at linked.</summary>
    None
}

/// <summary>A journey's or a part's last run, in the dot's precedence.</summary>
public enum DomainBehaviourRunState
{
    NeverRun,
    Stale,
    Failed,
    Passed
}

/// <summary>The words and slugs the Behaviour view writes a rung and a run with.</summary>
public static class DomainBehaviourWords
{
    /// <summary>A rung as the mark and its chip say it: <c>unit only</c>.</summary>
    public static string Of(DomainBehaviourRung rung) => rung switch
    {
        DomainBehaviourRung.NoTest => "no test",
        DomainBehaviourRung.Failed => "failed",
        DomainBehaviourRung.UnitOnly => "unit only",
        DomainBehaviourRung.Linked => "linked",
        DomainBehaviourRung.Passed => "passed",
        _ => "proven"
    };

    /// <summary>A rung as markup keys it: <c>unit-only</c>.</summary>
    public static string Slug(DomainBehaviourRung rung) => Of(rung).Replace(' ', '-');

    /// <summary>A run state as markup keys it: <c>never-run</c>.</summary>
    public static string Slug(DomainBehaviourRunState state) => state switch
    {
        DomainBehaviourRunState.Passed => "passed",
        DomainBehaviourRunState.Failed => "failed",
        DomainBehaviourRunState.Stale => "stale",
        _ => "never-run"
    };

    /// <summary>A run's date as the view writes it: <c>8 Dec</c>, in the reader's zone.</summary>
    public static string Date(DateTimeOffset at) => at.ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture);

    /// <summary>A run's date with its year: <c>8 Dec 2026</c>.</summary>
    public static string LongDate(DateTimeOffset at) => at.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Why a stale journey's run does not prove its page as it reads now: the page's
    /// signature and the one the run proved, or that the run recorded none. The
    /// journey's own page and the Behaviour view say it in the same words.</summary>
    public static string StaleReason(string? pageSignature, string? runSignature) =>
        runSignature is null
            ? "This run predates page signatures, so it cannot prove the page as it reads now."
            : $"The page has changed since this run: its signature is {pageSignature}, the run proved {runSignature}.";
}

/// <summary>A requirement's mark: its rung, and the highest level its tests reach —
/// <c>unit</c>, <c>seam</c>, <c>integration</c>, <c>e2e</c>, <c>bench</c> — or null.</summary>
public sealed record DomainBehaviourMark(DomainBehaviourRung Rung, string? Level)
{
    public string Word => DomainBehaviourWords.Of(Rung);

    public string Slug => DomainBehaviourWords.Slug(Rung);
}

/// <summary>A run's state, its date and how many of its parts passed.</summary>
public sealed record DomainBehaviourRun(DomainBehaviourRunState State, DateTimeOffset? RanAt, int Passed, int Total)
{
    public static readonly DomainBehaviourRun NeverRun = new(DomainBehaviourRunState.NeverRun, null, 0, 0);

    /// <summary>What the run pill says: <c>passed · 8 Dec · 5/5</c>,
    /// <c>stale · ran 21 Nov</c>, <c>never run</c>.</summary>
    public string Label => State switch
    {
        DomainBehaviourRunState.NeverRun => "never run",
        DomainBehaviourRunState.Stale => RanAt is { } at ? $"stale · ran {DomainBehaviourWords.Date(at)}" : "stale",
        _ => string.Join(" · ", new[]
        {
            State == DomainBehaviourRunState.Passed ? "passed" : "failed",
            RanAt is { } at ? DomainBehaviourWords.Date(at) : null,
            $"{Passed}/{Total}"
        }.Where(part => part is not null))
    };
}

/// <summary>One screenshot a journey's run left, or the place one would be.</summary>
/// <param name="Label">The <c>shot:</c> label.</param>
/// <param name="Image">Where the host finds the picture — opaque here, handed back to
/// the host's loader — or null: no run captured it.</param>
/// <param name="Journey">The key of the journey the shot is in.</param>
/// <param name="Stale">Whether the run that took it is stale: the shot is greyed.</param>
public sealed record DomainBehaviourShot(string Label, string Caption, string? Image, string Journey, bool Stale)
{
    /// <summary>When the shot's run ran, for its caption.</summary>
    public DateTimeOffset? RanAt { get; init; }

    /// <summary>Whether the shot's run came from the evidence ref. A page whose source
    /// is the committed run can still hold journeys the evidence ref published, and
    /// those shots must not carry the <em>committed run</em> badge.</summary>
    public bool FromEvidence { get; init; }
}

/// <summary>One Given / When / Then step of a journey part.</summary>
public sealed record DomainBehaviourStep(string Keyword, string Text);

/// <summary>The journey part a case's <c>Proved by:</c> names.</summary>
/// <param name="Journey">The journey's key.</param>
/// <param name="Number">The part's place in its journey, from 1.</param>
public sealed record DomainBehaviourCaseProof(
    string Journey,
    string JourneyTitle,
    string Part,
    string PartTitle,
    int Number,
    DomainBehaviourRunState State,
    DomainBehaviourShot? Shot);

/// <summary>One <c>#### Scenario:</c> case of a requirement.</summary>
/// <param name="Test">The test the case is named for, among the requirement's
/// <c>tests</c> — <c>seam · GoalsSeamTests.Landing_a_week_late</c> — or null.</param>
/// <param name="Result">How far the case's own proof reached.</param>
/// <param name="ProvedBy">The part that walks it, or null: proved at the seam only.</param>
public sealed record DomainBehaviourCase(
    string Title,
    string Anchor,
    IReadOnlyList<DomainScenarioStep> Steps,
    string? Test,
    DomainBehaviourRung Result,
    DomainBehaviourCaseProof? ProvedBy);

/// <summary>One requirement, its SHALL sentence first.</summary>
/// <param name="Key">Its reference, unique in the context: <c>tasks/requirements.md#…</c>.</param>
/// <param name="Shall">Its SHALL sentence as plain text, else its title.</param>
/// <param name="Feature">The key of the feature it belongs to, or null.</param>
/// <param name="Note">Why the mark stopped where it did, when that says more than
/// the mark: the trace's flags.</param>
public sealed record DomainBehaviourRequirement(
    string Key,
    string Title,
    string Shall,
    DomainBehaviourMark Mark,
    string? Feature,
    IReadOnlyList<DomainBehaviourCase> Cases,
    string? Note = null);

/// <summary>The feature a journey walks, by key and title.</summary>
public sealed record DomainBehaviourLink(string Key, string Title);

/// <summary>One feature, with the requirements that belong to it.</summary>
/// <param name="Key">Its reference: <c>tasks/features.md#capture</c>.</param>
/// <param name="Summary">Its lead's first sentence.</param>
/// <param name="Lead">Its lead whole, as plain text.</param>
/// <param name="SubFeatures">How many sub-features it holds.</param>
/// <param name="Journeys">The journeys whose <c>related</c> names it.</param>
public sealed record DomainBehaviourFeature(
    string Key,
    string Title,
    string Summary,
    string Lead,
    int SubFeatures,
    IReadOnlyList<DomainBehaviourRequirement> Requirements,
    IReadOnlyList<DomainBehaviourLink> Journeys)
{
    /// <summary>Its flow: the source of its first <c>mermaid</c> block before its first
    /// sub-heading, drawn after the lead when it is unfolded; null when it has none.</summary>
    public string? Diagram { get; init; }

    /// <summary>The weakest rung among its requirements, or null when it has none.</summary>
    public DomainBehaviourRung? Weakest => Requirements.Count == 0 ? null : Requirements.Min(requirement => requirement.Mark.Rung);

    /// <summary>What its mark says: <c>4/4 proven</c> when every requirement is proven,
    /// else how many sit on the weakest rung — <c>1 failed</c>, <c>2 unit only</c>.
    /// Null with no requirement.</summary>
    public string? WeakestLabel => Weakest switch
    {
        null => null,
        DomainBehaviourRung.Proven => $"{Requirements.Count}/{Requirements.Count} proven",
        { } rung => $"{Requirements.Count(requirement => requirement.Mark.Rung == rung)} {DomainBehaviourWords.Of(rung)}"
    };
}

/// <summary>The features of one features file: a split context's caption names its
/// file; an unsplit context's one group has none.</summary>
public sealed record DomainBehaviourFeatureGroup(string? Caption, IReadOnlyList<DomainBehaviourFeature> Features)
{
    public int RequirementCount => Features.Sum(feature => feature.Requirements.Count);
}

/// <summary>What a part's run proves: a case, and the requirement it is a case of.</summary>
public sealed record DomainBehaviourProof(string Case, string Requirement, string Shall, DomainBehaviourMark Mark);

/// <summary>One <c>###</c> part of a journey.</summary>
public sealed record DomainBehaviourPart(
    int Number,
    string Title,
    string Anchor,
    IReadOnlyList<DomainBehaviourStep> Steps,
    DomainBehaviourShot? Shot,
    DomainBehaviourRunState State,
    IReadOnlyList<DomainBehaviourProof> Proves);

/// <summary>One journey of the context.</summary>
/// <param name="Key">Its address: <c>tasks/scenarios.md#capture-a-task</c>.</param>
/// <param name="Summary">Its first line.</param>
/// <param name="Shots">One per <c>shot:</c> label, in order: the filmstrip.</param>
public sealed record DomainBehaviourJourney(
    string Key,
    string Title,
    string Summary,
    DomainBehaviourRun Run,
    IReadOnlyList<DomainBehaviourShot> Shots,
    IReadOnlyList<DomainBehaviourLink> Features,
    IReadOnlyList<DomainBehaviourPart> Parts)
{
    /// <summary>The signature of the journey's text on the page today.</summary>
    public string? Signature { get; init; }

    /// <summary>The signature of the text its last run walked; null when it never ran,
    /// or ran before runs recorded one. A stale journey's differs from <see cref="Signature"/>.</summary>
    public string? RunSignature { get; init; }
}

/// <summary>
/// A bounded context's behaviour as one graph: feature → requirement by
/// <c>related</c>, case → part by <c>Proved by:</c>, journey → feature by the journey's
/// <c>related</c>, and the feature → journey link derived from it. The Behaviour view
/// reads it from any of three roots; the host builds it, so the storybook draws what
/// the app draws.
/// </summary>
/// <param name="Requirements">Every requirement of the context, those of a feature and
/// those of none, in file order.</param>
public sealed record DomainBehaviour(
    string ContextName,
    IReadOnlyList<DomainBehaviourFeatureGroup> FeatureGroups,
    IReadOnlyList<DomainBehaviourRequirement> Requirements,
    IReadOnlyList<DomainBehaviourJourney> Journeys,
    DomainBehaviourSource Source,
    string SourceLine)
{
    public static DomainBehaviour Empty(string contextName) =>
        new(contextName, [], [], [], DomainBehaviourSource.None, string.Empty);

    public IEnumerable<DomainBehaviourFeature> Features => FeatureGroups.SelectMany(group => group.Features);

    public int FeatureCount => FeatureGroups.Sum(group => group.Features.Count);

    public int RequirementCount => Requirements.Count;

    public int JourneyCount => Journeys.Count;

    /// <summary>How many requirements stand on a rung; null counts them all.</summary>
    public int Count(DomainBehaviourRung? rung) =>
        rung is { } only ? Requirements.Count(requirement => requirement.Mark.Rung == only) : Requirements.Count;

    /// <summary>The requirements under a feature caption each, in the features' order,
    /// then those of no feature under "No feature".</summary>
    public IReadOnlyList<(DomainBehaviourLink? Feature, IReadOnlyList<DomainBehaviourRequirement> Requirements)> ByFeature(DomainBehaviourRung? rung = null)
    {
        var kept = Requirements.Where(requirement => rung is null || requirement.Mark.Rung == rung).ToList();
        var result = new List<(DomainBehaviourLink?, IReadOnlyList<DomainBehaviourRequirement>)>();
        foreach (var feature in Features)
        {
            var own = kept.Where(requirement => requirement.Feature == feature.Key).ToList();
            if (own.Count > 0) result.Add((new DomainBehaviourLink(feature.Key, feature.Title), own));
        }

        var known = Features.Select(feature => feature.Key).ToHashSet(StringComparer.Ordinal);
        var none = kept.Where(requirement => requirement.Feature is null || !known.Contains(requirement.Feature)).ToList();
        if (none.Count > 0) result.Add((null, none));
        return result;
    }

    /// <summary>The feature with this key, or null.</summary>
    public DomainBehaviourFeature? Feature(string? key) =>
        key is null ? null : Features.FirstOrDefault(feature => feature.Key == key);
}
