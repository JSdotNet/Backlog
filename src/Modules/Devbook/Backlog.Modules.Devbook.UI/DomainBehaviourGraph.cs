using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Builds the Behaviour view's one graph of a bounded context
/// (<c>.devbook/domain/devbook/features.md#behaviour-view</c>) from its features,
/// requirements and scenarios files, the trace table on the evidence ref and the
/// journeys' runs. Pure: files and tables in, the library's neutral records out, so
/// the view draws in the storybook what it draws here.
/// <list type="bullet">
/// <item>feature → requirement by the requirement group's or the requirement's
/// <c>related</c> (<see cref="DomainRequirements.Of"/>); a requirement no feature
/// names still belongs to the graph, under no feature;</item>
/// <item>case → part by its <c>Proved by:</c> line, and the part's Proves list in
/// reverse;</item>
/// <item>journey → feature by the journey's <c>related</c>, and feature → journey
/// derived from it.</item>
/// </list>
/// <para>
/// A requirement's rung is its trace row's — ran without passing reads failed — and,
/// with no row, linked or no test by its <c>tests</c>. One linked only at the unit
/// level where the file expects a seam or above reads unit only. A stale journey drops
/// the cases its parts prove, and their requirements, from proven to passed.
/// </para>
/// </summary>
public static class DomainBehaviourGraph
{
    /// <summary>The levels a domain requirement is expected at when no trace row says
    /// (devbook's <c>BEHAVIOUR_TEST_LEVELS.domain.requirement</c>).</summary>
    private static readonly string[] RequirementLevels = ["seam", "integration", "e2e"];

    /// <summary>The test levels, lowest first: the level tag is the highest one linked.</summary>
    private static readonly string[] Levels = ["unit", "seam", "integration", "e2e", "count", "bench"];

    /// <param name="contextName">The context's name, as its page heads it.</param>
    /// <param name="contextSlug">Its folder under the domain folder: <c>tasks</c>.</param>
    /// <param name="files">Every file of the context the page read, scenarios files included.</param>
    /// <param name="trace">The trace table on the evidence ref, or null.</param>
    /// <param name="catalog">The repository's journeys and their runs, or null.</param>
    public static DomainBehaviour Build(
        string contextName,
        string contextSlug,
        IReadOnlyList<DomainChapterFile> files,
        DevbookTraceTable? trace,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookFolderSetting>? folders = null)
    {
        ArgumentNullException.ThrowIfNull(files);

        var scenarioFiles = files.Where(file => ScenarioPageParser.IsScenariosFileName(file.Path)).ToList();
        var chapterFiles = files.Where(file => !scenarioFiles.Contains(file)).ToList();
        var featureFiles = chapterFiles.Where(file => KindOf(file.Path) == "features").ToList();
        var requirementFiles = chapterFiles.Where(file => KindOf(file.Path) == "requirements").ToList();

        // The features, and which feature each requirement belongs to: the first that names it.
        var read = featureFiles.Select(file => (Chapter: file, Features: DomainFeatures.Read(file, chapterFiles))).ToList();
        var featureOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, features) in read)
        {
            foreach (var feature in features)
            {
                var named = feature.Chapter.Related.Select(related => DomainUnits.Resolve(related, file.Path));
                foreach (var requirement in DomainRequirements.Of(feature.Reference, named, requirementFiles).Requirements)
                {
                    featureOf.TryAdd(DomainUnits.Normalize(requirement.Reference), feature.Reference);
                }
            }
        }

        var featureTitles = read.SelectMany(entry => entry.Features)
            .GroupBy(feature => feature.Reference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Title, StringComparer.Ordinal);

        var scenarios = ContextScenarios(contextSlug, catalog);
        var journeys = scenarios.Select(scenario => Journey(scenario, scenarioFiles, featureTitles)).ToList();

        var requirements = new List<DomainBehaviourRequirement>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in requirementFiles)
        {
            var rows = trace?.ForDocument(file.Path, folders);
            foreach (var requirement in DomainRequirements.Groups(file, chapterFiles).SelectMany(group => group.Requirements))
            {
                var key = DomainUnits.Normalize(requirement.Reference);
                if (!seen.Add(key)) continue;

                requirements.Add(Requirement(file, requirement, key, featureOf.GetValueOrDefault(key), rows, catalog, scenarios, journeys));
            }
        }

        journeys = [.. journeys.Select(journey => journey with { Parts = [.. journey.Parts.Select(part => part with { Proves = Proves(journey, part, requirements) })] })];

        var groups = read
            .Select(entry => new DomainBehaviourFeatureGroup(
                featureFiles.Count > 1 ? entry.Chapter.Title : null,
                [.. entry.Features.Select(feature => new DomainBehaviourFeature(
                    feature.Reference,
                    feature.Title,
                    feature.Summary,
                    Lead(feature.Chapter.Prose),
                    feature.SubFeatures.Count,
                    [.. requirements.Where(requirement => requirement.Feature == feature.Reference)],
                    [.. journeys.Where(journey => journey.Features.Any(link => link.Key == feature.Reference)).Select(journey => new DomainBehaviourLink(journey.Key, journey.Title))])
                {
                    Diagram = Diagram(feature.Chapter.Prose)
                })]))
            .ToList();

        var (source, line) = Source(trace, scenarios);
        return new DomainBehaviour(contextName, groups, requirements, journeys, source, line);
    }

    /// <summary>The journeys of the context: those of its scenarios files, split ones too.</summary>
    private static IReadOnlyList<DevbookScenario> ContextScenarios(string contextSlug, DevbookScenarioCatalog? catalog)
    {
        if (catalog is null) return [];

        var prefix = DomainUnits.Normalize(contextSlug).TrimEnd('/') + "/";
        return [.. catalog.Scenarios.Where(scenario =>
        {
            var path = DomainUnits.Normalize(scenario.DomainPath);
            return path.StartsWith(prefix, StringComparison.Ordinal)
                && !path[prefix.Length..].Contains('/')
                && ScenarioPageParser.IsScenariosFileName(path);
        })];
    }

    private static string JourneyKey(DevbookScenario scenario) => $"{DomainUnits.Normalize(scenario.DomainPath)}#{scenario.Slug}";

    private static DomainBehaviourJourney Journey(
        DevbookScenario scenario,
        IReadOnlyList<DomainChapterFile> scenarioFiles,
        IReadOnlyDictionary<string, string> featureTitles)
    {
        var key = JourneyKey(scenario);
        var journey = scenario.Journey;
        var stale = scenario.State == ScenarioState.Stale;

        var shots = journey.Shots
            .DistinctBy(shot => shot.Label, StringComparer.Ordinal)
            .Select(shot => Shot(scenario, key, shot, stale))
            .ToList();

        var parts = journey.Parts
            .Select((part, index) => new DomainBehaviourPart(
                index + 1,
                part.Title,
                part.Anchor,
                [.. part.Steps.Select(step => new DomainBehaviourStep(step.Keyword ?? string.Empty, step.Text))],
                part.Shots.FirstOrDefault() is { } first ? Shot(scenario, key, first, stale) : null,
                State(ScenarioReferences.PartState(scenario.Signature, scenario.Run, part.Anchor)),
                []))
            .ToList();

        var run = scenario.Run is { } ran
            ? new DomainBehaviourRun(
                State(scenario.State),
                ran.RanAt,
                journey.Parts.Count(part => ran.Part(part.Anchor)?.Outcome == ScenarioOutcome.Passed),
                journey.Parts.Count)
            : DomainBehaviourRun.NeverRun with { Total = journey.Parts.Count };

        var page = DomainUnits.Normalize(journey.Path);
        var summary = scenarioFiles
            .Where(file => DomainUnits.Normalize(file.Path) == page)
            .SelectMany(file => file.Chapters)
            .FirstOrDefault(chapter => chapter.Anchor == journey.Slug)?.Summary ?? string.Empty;

        var features = (journey.Meta.TryGetValue("related", out var related) ? related.AsList() : [])
            .Select(entry => DomainUnits.Resolve(entry, journey.Path))
            .Where(featureTitles.ContainsKey)
            .Distinct(StringComparer.Ordinal)
            .Select(reference => new DomainBehaviourLink(reference, featureTitles[reference]))
            .ToList();

        return new DomainBehaviourJourney(key, journey.Title, summary, run, shots, features, parts)
        {
            Signature = scenario.Signature,
            RunSignature = scenario.Run?.Signature
        };
    }

    private static DomainBehaviourShot Shot(DevbookScenario scenario, string journey, ScenarioShotPoint point, bool stale) =>
        new(point.Label, point.Caption, scenario.ShotFile(point.Label), journey, stale)
        {
            RanAt = scenario.Run?.Shots.TryGetValue(point.Label, out var taken) == true ? taken.RanAt ?? scenario.Run.RanAt : null,
            FromEvidence = scenario.Evidence is not null
        };

    private static DomainBehaviourRunState State(ScenarioState state) => state switch
    {
        ScenarioState.Passed => DomainBehaviourRunState.Passed,
        ScenarioState.Failed => DomainBehaviourRunState.Failed,
        ScenarioState.Stale => DomainBehaviourRunState.Stale,
        _ => DomainBehaviourRunState.NeverRun
    };

    private static DomainBehaviourRequirement Requirement(
        DomainChapterFile file,
        DomainRequirement requirement,
        string key,
        string? feature,
        IReadOnlyDictionary<string, DevbookTraceRow>? rows,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookScenario> scenarios,
        IReadOnlyList<DomainBehaviourJourney> journeys)
    {
        var anchor = key[(key.IndexOf('#') + 1)..];
        var row = rows is not null && rows.TryGetValue(anchor, out var found) ? found : null;
        var links = requirement.Tests.Select(Link).ToList();

        var proofs = requirement.Scenarios
            .Select(scenario => (Scenario: scenario, Proof: ProvedBy(file.Path, scenario, catalog, scenarios, journeys)))
            .ToList();
        var walked = proofs.Any(entry => entry.Proof is not null);

        var linked = row is { Linked.Count: > 0 } ? row.Linked : [.. links.Select(link => link.Level).Where(level => level.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        var expected = row is { Expected.Count: > 0 } ? row.Expected : RequirementLevels;
        var unitOnly = !walked
            && linked.Count > 0
            && linked.All(level => string.Equals(level, "unit", StringComparison.OrdinalIgnoreCase))
            && !expected.Contains("unit", StringComparer.OrdinalIgnoreCase);

        var reached = row is not null
            ? row.Rung switch
            {
                DevbookProofRung.Proven => DomainBehaviourRung.Proven,
                DevbookProofRung.Passed => DomainBehaviourRung.Passed,
                DevbookProofRung.Ran => DomainBehaviourRung.Failed,
                DevbookProofRung.Linked => DomainBehaviourRung.Linked,
                _ => walked ? DomainBehaviourRung.Linked : DomainBehaviourRung.NoTest
            }
            : links.Count > 0 || walked ? DomainBehaviourRung.Linked : DomainBehaviourRung.NoTest;

        var cases = proofs
            .Select(entry => new DomainBehaviourCase(
                entry.Scenario.Title,
                entry.Scenario.Anchor,
                entry.Scenario.Steps,
                CaseTest(entry.Scenario.Title, links),
                CaseResult(entry.Proof, reached, links.Count > 0),
                entry.Proof))
            .ToList();

        var rung = reached is DomainBehaviourRung.NoTest or DomainBehaviourRung.Failed ? reached
            : unitOnly ? DomainBehaviourRung.UnitOnly
            : reached;

        // A stale journey proves nothing about today's journey: its cases read passed.
        if (rung == DomainBehaviourRung.Proven && cases.Any(@case => @case.ProvedBy?.State == DomainBehaviourRunState.Stale))
        {
            rung = DomainBehaviourRung.Passed;
        }

        var level = linked
            .Select(entry => Array.FindIndex(Levels, known => string.Equals(known, entry, StringComparison.OrdinalIgnoreCase)))
            .Where(index => index >= 0)
            .DefaultIfEmpty(walked ? Array.IndexOf(Levels, "e2e") : -1)
            .Max();

        var note = row is { Flags.Count: > 0 }
            ? string.Join(" · ", row.Flags.Select(flag => flag.Flag))
            : unitOnly ? "wrong level: linked at the unit level only, where a requirement is proved at a seam or above" : null;

        return new DomainBehaviourRequirement(
            key,
            requirement.Title,
            requirement.Shall.Length > 0 ? DomainUnits.Plain(requirement.Shall) : requirement.Title,
            new DomainBehaviourMark(rung, level < 0 ? null : Levels[level]),
            feature,
            cases,
            note);
    }

    /// <summary>The part a case's <c>Proved by:</c> line names, with its journey's run.
    /// A target is read from the requirements file's folder, the way devbook's checker
    /// reads it, and found among every journey of the repository.</summary>
    private static DomainBehaviourCaseProof? ProvedBy(
        string fromPath,
        DomainScenario scenario,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookScenario> context,
        IReadOnlyList<DomainBehaviourJourney> journeys)
    {
        if (catalog is null) return null;

        foreach (var target in ScenarioReferences.ProvedByTargets(scenario.Prose, null))
        {
            if (ScenarioReferences.ResolveTarget(fromPath, target) is not { } resolved) continue;

            var page = DomainUnits.Normalize(resolved.Page);
            var journey = context.Concat(catalog.Scenarios).FirstOrDefault(candidate =>
                DomainUnits.Normalize(candidate.Journey.Path) == page
                && ScenarioReferences.FindPart(candidate.Journey, resolved.Anchor) is not null);
            if (journey is null) continue;

            var part = ScenarioReferences.FindPart(journey.Journey, resolved.Anchor)!;
            var key = JourneyKey(journey);
            var drawn = journeys.FirstOrDefault(candidate => candidate.Key == key)?.Parts.FirstOrDefault(candidate => candidate.Anchor == part.Anchor);
            var stale = journey.State == ScenarioState.Stale;

            return new DomainBehaviourCaseProof(
                key,
                journey.Title,
                part.Anchor,
                part.Title,
                drawn?.Number ?? journey.Journey.Parts.ToList().IndexOf(part) + 1,
                stale ? DomainBehaviourRunState.Stale : State(ScenarioReferences.PartState(journey.Signature, journey.Run, part.Anchor)),
                drawn?.Shot ?? (part.Shots.FirstOrDefault() is { } shot ? Shot(journey, key, shot, stale) : null));
        }

        return null;
    }

    /// <summary>A case's own result: the part that walks it, else its requirement's row —
    /// a case is named for its seam test, but the run records the requirement's result.</summary>
    private static DomainBehaviourRung CaseResult(DomainBehaviourCaseProof? proof, DomainBehaviourRung requirement, bool linked)
    {
        if (proof is not null)
        {
            return proof.State switch
            {
                DomainBehaviourRunState.Passed => requirement == DomainBehaviourRung.Proven ? DomainBehaviourRung.Proven : DomainBehaviourRung.Passed,
                DomainBehaviourRunState.Stale => requirement >= DomainBehaviourRung.Passed ? DomainBehaviourRung.Passed : DomainBehaviourRung.Linked,
                DomainBehaviourRunState.Failed => DomainBehaviourRung.Failed,
                _ => DomainBehaviourRung.Linked
            };
        }

        return requirement switch
        {
            DomainBehaviourRung.Proven or DomainBehaviourRung.Passed => DomainBehaviourRung.Passed,
            DomainBehaviourRung.Failed => DomainBehaviourRung.Failed,
            DomainBehaviourRung.NoTest => DomainBehaviourRung.NoTest,
            _ => linked ? DomainBehaviourRung.Linked : DomainBehaviourRung.NoTest
        };
    }

    /// <summary>The test a case is named for — <c>Landing a week late</c> is
    /// <c>…SeamTests.Landing_a_week_late</c> — as its level and its class and method.</summary>
    private static string? CaseTest(string title, IReadOnlyList<(string Level, string Selector)> links)
    {
        var wanted = Letters(title);
        if (wanted.Length == 0) return null;

        foreach (var (level, selector) in links)
        {
            var segments = selector.Split('.');
            if (Letters(segments[^1]) != wanted) continue;

            var name = segments.Length > 1 ? $"{segments[^2]}.{segments[^1]}" : segments[^1];
            return level.Length > 0 ? $"{level} · {name}" : name;
        }

        return null;
    }

    private static string Letters(string text) =>
        new([.. text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    /// <summary>A <c>tests</c> entry taken apart: <c>level:runner:selector</c>.</summary>
    private static (string Level, string Selector) Link(string raw)
    {
        var parts = raw.Split(':', 3);
        return parts.Length == 3 ? (parts[0].Trim(), parts[2].Trim()) : (string.Empty, raw.Trim());
    }

    /// <summary>The cases a part's run proves, each with the requirement it is a case of.</summary>
    private static IReadOnlyList<DomainBehaviourProof> Proves(
        DomainBehaviourJourney journey,
        DomainBehaviourPart part,
        IReadOnlyList<DomainBehaviourRequirement> requirements) =>
        [
            .. requirements.SelectMany(requirement => requirement.Cases
                .Where(@case => @case.ProvedBy is { } proof && proof.Journey == journey.Key && proof.Part == part.Anchor)
                .Select(@case => new DomainBehaviourProof(@case.Title, requirement.Key, requirement.Shall, requirement.Mark)))
        ];

    /// <summary>Where the proof came from, and the line that says so.</summary>
    private static (DomainBehaviourSource Source, string Line) Source(DevbookTraceTable? trace, IReadOnlyList<DevbookScenario> scenarios)
    {
        if (trace is not null)
        {
            return (DomainBehaviourSource.Evidence,
                $"Proof from {trace.EvidenceRef ?? DevbookEvidence.DefaultRef} · trace of {trace.ShortCommit ?? "an unnamed commit"}"
                + (trace.RanAt is { } at ? $", run {DomainBehaviourWords.LongDate(at)}" : string.Empty)
                + $" · testing level {trace.TestingLevel}");
        }

        var ran = scenarios.Where(scenario => scenario.Run is not null).ToList();
        if (ran.Count > 0)
        {
            var ranAt = ran.Select(scenario => scenario.Run?.RanAt).Where(at => at is not null).Max();

            // Every run came from the evidence ref, which published no readable trace:
            // the proof is still the evidence's, so it must not read as committed.
            if (ran.All(scenario => scenario.Evidence is not null))
            {
                var evidence = ran[0].Evidence!;
                return (DomainBehaviourSource.Evidence,
                    $"Proof from {evidence.Ref} · runs of {evidence.ShortCommit}"
                    + (ranAt is { } published ? $", run {DomainBehaviourWords.LongDate(published)}" : string.Empty)
                    + " · no readable trace");
            }

            return (DomainBehaviourSource.Committed,
                "Proof from the run committed beside scenarios.md"
                + (ranAt is { } at ? $" ({DomainBehaviourWords.LongDate(at)})" : string.Empty)
                + $" · {DevbookEvidence.DefaultRef} holds no trace");
        }

        return (DomainBehaviourSource.None, "No evidence yet · marks stop at linked, and no run has left a screenshot");
    }

    /// <summary>A feature's lead: its own paragraphs before its first sub-heading, as
    /// plain text, one paragraph to a line.</summary>
    private static string Lead(string prose)
    {
        var paragraphs = new List<string>();
        var current = new List<string>();
        var inFence = false;
        foreach (var raw in prose.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence) continue;
            if (line.StartsWith('#')) break;
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            current.Add(line);
        }

        Flush();
        return string.Join("\n", paragraphs);

        void Flush()
        {
            if (current.Count == 0) return;
            paragraphs.Add(DomainUnits.Plain(string.Join(' ', current)));
            current.Clear();
        }
    }

    /// <summary>A feature's flow: the source of its first <c>mermaid</c> block before its
    /// first sub-heading, or null. Other fences, <c>meta</c> among them, are skipped.</summary>
    private static string? Diagram(string prose)
    {
        string? language = null;
        List<string>? body = null;
        foreach (var raw in prose.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            var fence = line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal);
            if (language is null)
            {
                if (fence)
                {
                    language = line[3..].Trim();
                    body = [];
                    continue;
                }

                if (line.StartsWith('#')) return null;
                continue;
            }

            if (fence)
            {
                if (string.Equals(language, "mermaid", StringComparison.OrdinalIgnoreCase) && body!.Count > 0)
                {
                    return string.Join("\n", body).TrimEnd();
                }

                language = null;
                continue;
            }

            body!.Add(raw.TrimEnd());
        }

        return null;
    }

    /// <summary>The kind a file's name says it is: <c>features</c> for <c>features.checkout.md</c>.</summary>
    private static string KindOf(string path)
    {
        var name = DomainUnits.Normalize(path);
        name = name[(name.LastIndexOf('/') + 1)..];
        var dot = name.IndexOf('.');
        return dot < 0 ? name : name[..dot];
    }
}
