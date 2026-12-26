using Backlog.SharedKernel.Devbook;

namespace Backlog.UI.Components.Devbook;

/// <summary>A chapter another chapter names, as a line on a page reads it: its
/// heading where the context holds it, and the reference that opens it.</summary>
/// <param name="Title">The chapter's heading as written, or — for a chapter the
/// context's files do not hold — its anchor in words.</param>
/// <param name="Reference">The path and anchor as resolved, spelled the way the
/// host spells the context's own files: <c>.devbook/domain/work/domain.task.md#task</c>.</param>
/// <param name="Known">Whether the chapter is one of the context's own, so the
/// page can open it in place rather than through the Devbook menu.</param>
public sealed record DomainNamedChapter(string Title, string Reference, bool Known);

/// <summary>What gates or configures a feature: the <c>feature-flag</c> or
/// <c>setting</c> its block names.</summary>
public enum DomainFeatureGateKind
{
    /// <summary>A switch decided at release.</summary>
    Flag,

    /// <summary>A value a person chooses.</summary>
    Setting
}

/// <summary>The flag or setting a feature hangs on.</summary>
public sealed record DomainFeatureGate(DomainFeatureGateKind Kind, DomainNamedChapter Chapter)
{
    /// <summary>What the gate is, in a word: <c>Flag</c> or <c>Setting</c>.</summary>
    public string Word => Kind == DomainFeatureGateKind.Flag ? "Flag" : "Setting";

    /// <summary>A setting's <c>scope</c> as its chapter states it — <c>user</c> —
    /// or <see langword="null"/>: a flag, or a chapter the files read do not hold
    /// or that states none.</summary>
    public string? Scope { get; init; }

    /// <summary>The gate chapter's <c>default</c> as it states it — <c>off</c>,
    /// <c>none</c> — or <see langword="null"/> where it states none.</summary>
    public string? Default { get; init; }

    /// <summary>What the gate's chapter states beyond its name, in reading order:
    /// a setting's scope, then <c>default off</c>. Each is left out when its
    /// field is.</summary>
    public IReadOnlyList<string> Facts =>
    [
        .. Scope is { } scope ? [scope] : Array.Empty<string>(),
        .. Default is { } value ? [$"default {value}"] : Array.Empty<string>()
    ];

    /// <summary>The kind in a lower-case word: <c>flag</c> or <c>setting</c>.</summary>
    public string KindWord => Word.ToLowerInvariant();

    /// <summary>What a gate chip's tooltip reads: its kind and name, then what
    /// its chapter states — <c>Flag: Inbox pane · default off</c>.</summary>
    public string Description => $"{Word}: {Chapter.Title}" + string.Concat(Facts.Select(fact => " · " + fact));

    /// <summary>What a gate chip that follows to its chapter is called: <c>Gated
    /// by flag Inbox pane</c>, <c>Configured by setting Brain folder</c>.</summary>
    public string Spoken => $"{(Kind == DomainFeatureGateKind.Setting ? "Configured by" : "Gated by")} {KindWord} {Chapter.Title}";
}

/// <summary>A decision record a feature's <c>related</c> names.</summary>
/// <param name="Label">The record by its number, its folder named:
/// <c>ADR 0090</c>, or <c>Guideline ADR 0012</c> for one under
/// <c>adr/guidelines/</c>.</param>
/// <param name="Words">The file name's slug read as words: <c>The domain view
/// reads by unit</c>.</param>
/// <param name="Reference">The path, and any anchor, as <c>related</c> wrote it.</param>
public sealed record DomainDecision(string Label, string Words, string Reference)
{
    /// <summary>The label and the words: what a listener hears and the tooltip reads.</summary>
    public string Name => Words.Length == 0 ? Label : $"{Label} — {Words}";
}

/// <summary>How many requirements a feature has, and how many of them a test is
/// linked to.</summary>
public sealed record DomainProofTally(int Count, int Proved)
{
    public static readonly DomainProofTally None = new(0, 0);
}

/// <summary>
/// One feature as the Features page draws it (local ADR 0090 §4): a card in the
/// column of what it builds on, and the detail picking it opens.
/// </summary>
/// <param name="Key">The chapter's anchor, unique on the page.</param>
/// <param name="Reference">The feature's own reference, beneath the domain
/// folder.</param>
/// <param name="Status">The block's <c>status</c>, or <see langword="null"/>.</param>
/// <param name="Depth">How many features of the context it builds on, end to
/// end: 0 for one that builds on none of them.</param>
public sealed record DomainFeature(
    string Key,
    string Title,
    string Reference,
    string? Status,
    string Summary,
    IReadOnlyList<DomainNamedChapter> SubFeatures,
    DomainFeatureGate? Gate,
    IReadOnlyList<DomainNamedChapter> BuildsOn,
    IReadOnlyList<DomainNamedChapter> ModelChapters,
    DomainNamedChapter? RequirementsGroup,
    DomainProofTally Requirements,
    int Depth,
    DomainChapter Chapter)
{
    /// <summary>What is always true of what the feature uses: the rules its
    /// requirements lean on, as Requirements lists them under its group, else
    /// the rules about the feature and the chapters its <c>related</c> names.</summary>
    public IReadOnlyList<DomainRule> Rules { get; init; } = [];

    /// <summary>The decision records its <c>related</c> names, each once, in the
    /// order written (<see cref="DomainFeatures.DecisionsOf"/>).</summary>
    public IReadOnlyList<DomainDecision> Decisions { get; init; } = [];

    /// <summary>Proposed and not yet agreed: drawn dashed.</summary>
    public bool IsProposed => string.Equals(Status, "proposed", StringComparison.OrdinalIgnoreCase);

    /// <summary>Out of force: struck through, after the rest of its column.</summary>
    public bool IsDeprecated => string.Equals(Status, "deprecated", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One column of the Features page: the features that build on the
/// same number of the context's features.</summary>
public sealed record DomainFeatureColumn(int Depth, IReadOnlyList<DomainFeature> Features)
{
    /// <summary>What the column's heading says.</summary>
    public string Title => Depth switch
    {
        0 => "Builds on nothing here",
        1 => "Builds on one feature",
        _ => $"Builds on {Depth} levels"
    };
}

/// <summary>
/// Reads the Features page of the Domain view from a context's files, from what the
/// chapters already say (local ADR 0090 §4). Pure: text in, records out, so the storybook
/// draws the page the app draws from a repository.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-features-stand-in-columns-by-what-they-build-on</remarks>
public static class DomainFeatures
{
    /// <summary>
    /// The features <paramref name="page"/> holds, in columns by what they build
    /// on. <paramref name="contextFiles"/> is every file of the context the page
    /// is in — its other features files, so a split file's feature still counts
    /// what the base file's features build on, and its requirements, domain, model
    /// and context files, which name its requirements, model chapters and gate.
    /// </summary>
    public static IReadOnlyList<DomainFeatureColumn> Columns(DomainChapterFile page, IReadOnlyList<DomainChapterFile> contextFiles)
    {
        var features = Read(page, contextFiles);
        return
        [
            .. features
                .GroupBy(feature => feature.Depth)
                .OrderBy(group => group.Key)
                .Select(group => new DomainFeatureColumn(
                    group.Key,
                    [.. group.Where(feature => !feature.IsDeprecated), .. group.Where(feature => feature.IsDeprecated)]))
        ];
    }

    /// <summary>The features <paramref name="page"/> holds, in file order.</summary>
    public static IReadOnlyList<DomainFeature> Read(DomainChapterFile page, IReadOnlyList<DomainChapterFile> contextFiles)
    {
        var files = contextFiles.Any(file => SamePath(file.Path, page.Path)) ? contextFiles : [.. contextFiles, page];
        var index = DomainChapterIndex.Of(files);

        // Every feature of the context, so a depth counts the whole chain.
        var everyFeature = files
            .SelectMany(file => file.AllChapters().Where(IsFeature).Select(chapter => (File: file, Chapter: chapter)))
            .GroupBy(entry => DomainUnits.Normalize(entry.File.ReferenceTo(entry.Chapter)), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);

        var requirementFiles = files.Where(file => KindOf(file.Path) == "requirements").ToList();
        var catalog = DomainRuleCatalog.Of(files);
        var groupsOf = new Dictionary<string, IReadOnlyList<DomainRequirementGroup>>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<DomainFeature>();
        foreach (var chapter in page.AllChapters().Where(IsFeature))
        {
            var key = chapter.Anchor;
            for (var n = 1; !keys.Add(key); n++) key = $"{chapter.Anchor}-{n}";

            var reference = DomainUnits.Normalize(page.ReferenceTo(chapter));
            var requirements = DomainRequirements.Of(reference, chapter.Related.Select(related => DomainUnits.Resolve(related, page.Path)), requirementFiles);

            result.Add(new DomainFeature(
                key,
                chapter.Title,
                reference,
                chapter.Status,
                chapter.Summary,
                [.. chapter.Descendants().Where(child => child.Type == "sub-feature").Select(child => new DomainNamedChapter(child.Title, page.ReferenceTo(child), Known: true))],
                Gate(chapter, page.Path, index),
                [.. chapter.ListField("depends-on").Select(entry => index.Name(DomainUnits.Resolve(entry, page.Path)))],
                [
                    .. chapter.Related
                        .Select(related => DomainUnits.Resolve(related, page.Path))
                        .Where(IsModelChapter)
                        .Distinct(StringComparer.Ordinal)
                        .Select(index.Name)
                        // The aggregate's domain chapter and its model section share a
                        // heading; the reader is shown the name once, the first written.
                        .DistinctBy(chapter => chapter.Title, StringComparer.OrdinalIgnoreCase)
                ],
                requirements.Group is { } group ? index.Name(group) : null,
                new DomainProofTally(requirements.Requirements.Count, requirements.Requirements.Count(requirement => requirement.Proved)),
                Depth(reference, everyFeature, depths, []),
                chapter)
            {
                Rules = RulesOf(reference, chapter, page, requirements.Group, requirementFiles, files, catalog, groupsOf),
                Decisions = DecisionsOf(chapter.Related, page.Path)
            });
        }
        return result;
    }

    /// <summary>The rules a feature shows: those its requirements group lists
    /// (<see cref="DomainRequirements.Groups"/>), else those about the feature or
    /// a chapter its <c>related</c> names.</summary>
    private static IReadOnlyList<DomainRule> RulesOf(
        string reference,
        DomainChapter chapter,
        DomainChapterFile page,
        string? group,
        IReadOnlyList<DomainChapterFile> requirementFiles,
        IReadOnlyList<DomainChapterFile> files,
        DomainRuleCatalog catalog,
        Dictionary<string, IReadOnlyList<DomainRequirementGroup>> groupsOf)
    {
        if (catalog.Units.Count == 0) return [];
        if (group is not null)
        {
            var path = DomainUnits.PathOf(group);
            var file = requirementFiles.FirstOrDefault(candidate => DomainUnits.Normalize(candidate.Path) == path);
            if (file is not null)
            {
                if (!groupsOf.TryGetValue(path, out var groups)) groupsOf[path] = groups = DomainRequirements.Groups(file, files);
                var listed = catalog.InOrder(groups
                    .Where(candidate => candidate.Reference == group)
                    .SelectMany(candidate => candidate.AlwaysTrue)
                    .SelectMany(unit => unit.Listed));
                if (listed.Count > 0) return listed;
            }
        }
        return catalog.About(chapter.Related.Select(related => DomainUnits.Resolve(related, page.Path)).Prepend(reference));
    }

    /// <summary>
    /// The flag or setting <paramref name="chapter"/> — a feature written in
    /// <paramref name="path"/> — hangs on, with the <c>scope</c> and
    /// <c>default</c> its gate chapter states where <paramref name="index"/> holds
    /// that chapter: a gate in another context's <c>context.md</c> is not among
    /// the files read, and reads as its name and kind alone. Shared with
    /// <see cref="DomainRequirements.Groups"/>, whose feature headings name it too.
    /// </summary>
    internal static DomainFeatureGate? Gate(DomainChapter chapter, string path, DomainChapterIndex index)
    {
        DomainFeatureGateKind kind;
        string entry;
        if (chapter.ListField("feature-flag").FirstOrDefault() is { } flag) (kind, entry) = (DomainFeatureGateKind.Flag, flag);
        else if (chapter.ListField("setting").FirstOrDefault() is { } setting) (kind, entry) = (DomainFeatureGateKind.Setting, setting);
        else return null;

        var reference = DomainUnits.Resolve(entry, path);
        var gate = index.Chapter(reference);
        return new DomainFeatureGate(kind, index.Name(reference))
        {
            Scope = kind == DomainFeatureGateKind.Setting ? gate?.Field("scope") : null,
            Default = gate?.Field("default")
        };
    }

    /// <summary>
    /// The decision records among <paramref name="related"/>, written in
    /// <paramref name="path"/>: each entry whose path has an <c>arc42/adr/</c>
    /// or <c>architecture/adr/</c> segment and whose file name starts with its four-digit number. Each file once,
    /// in the order written, its first anchor kept; a history file is no record.
    /// The record's heading is not read: the file name is what the convention fixes.
    /// </summary>
    internal static IReadOnlyList<DomainDecision> DecisionsOf(IEnumerable<string> related, string path)
    {
        var result = new List<DomainDecision>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in related)
        {
            var reference = Spelled(entry, path);
            var file = DomainUnits.PathOf(reference);
            if (ConventionalRecordPath(file) is not { } conventionalPath || DevbookDecisionHistory.IsHistoryPath(conventionalPath)) continue;

            var name = file[(file.LastIndexOf('/') + 1)..];
            if (name.Length < 5 || !name[..4].All(char.IsAsciiDigit) || name[4] != '-') continue;
            if (!seen.Add(file)) continue;

            var guideline = file.Contains("/adr/guidelines/", StringComparison.OrdinalIgnoreCase);
            var slug = name[5..];
            if (slug.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) slug = slug[..^3];
            result.Add(new DomainDecision(
                $"{(guideline ? "Guideline ADR" : "ADR")} {name[..4]}",
                slug.Length == 0 ? string.Empty : DomainChapterIndex.Words(slug),
                reference));
        }
        return result;
    }

    /// <summary>The part of a file's path from the architecture folder on, in the
    /// conventional spelling; null when it has no such folder with an <c>adr/</c> in it.</summary>
    private static string? ConventionalRecordPath(string file)
    {
        foreach (var name in DevbookPaths.FolderSpellings(DevbookPaths.ArchitectureArea))
        {
            var adr = file.IndexOf($"{name}/adr/", StringComparison.OrdinalIgnoreCase);
            if (adr == 0 || (adr > 0 && file[adr - 1] is '/' or '.')) return $".{DevbookPaths.ArchitectureArea}{file[(adr + name.Length)..]}";
        }

        return null;
    }

    /// <summary>A <c>related</c> entry as a repository path: as written when it
    /// is rooted, else resolved against <paramref name="path"/>'s folder, spelled
    /// as that path is.</summary>
    private static string Spelled(string entry, string path)
    {
        var text = entry.Trim().Trim('"', '\'').Replace('\\', '/');
        if (text.StartsWith('/')) return text.TrimStart('/');
        if (text.StartsWith('.') && !text.StartsWith("./", StringComparison.Ordinal) && !text.StartsWith("../", StringComparison.Ordinal)) return text;

        return DomainUnits.Relative(text, path);
    }

    /// <summary>How many of the context's features <paramref name="reference"/>
    /// builds on, end to end. A feature in another context, or one the context
    /// does not hold, adds nothing; a cycle stops where it closes.</summary>
    private static int Depth(
        string reference,
        IReadOnlyDictionary<string, (DomainChapterFile File, DomainChapter Chapter)> features,
        Dictionary<string, int> depths,
        HashSet<string> visiting)
    {
        if (depths.TryGetValue(reference, out var known)) return known;
        if (!features.TryGetValue(reference, out var feature) || !visiting.Add(reference)) return 0;

        var depth = 0;
        foreach (var entry in feature.Chapter.ListField("depends-on"))
        {
            var target = DomainUnits.Resolve(entry, feature.File.Path);
            if (!features.ContainsKey(target) || visiting.Contains(target)) continue;
            depth = Math.Max(depth, Depth(target, features, depths, visiting) + 1);
        }

        visiting.Remove(reference);
        depths[reference] = depth;
        return depth;
    }

    private static bool IsFeature(DomainChapter chapter) => chapter.Type == "feature";

    /// <summary>Whether a reference names a chapter of the model: the context's
    /// <c>domain.md</c> or <c>model.md</c>, or a split of either — never its
    /// invariants, which are Always true's.</summary>
    private static bool IsModelChapter(string reference) =>
        KindOf(DomainUnits.PathOf(reference)) is "domain" or "model"
        && !DomainUnits.PathOf(reference).EndsWith(".invariants.md", StringComparison.Ordinal);

    /// <summary>The kind a file's name says it is: the part of its name before
    /// the first dot — <c>features</c> for <c>features.checkout.md</c>.</summary>
    internal static string KindOf(string path)
    {
        var name = DomainUnits.Normalize(path);
        var slash = name.LastIndexOf('/');
        if (slash >= 0) name = name[(slash + 1)..];
        var dot = name.IndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(DomainUnits.Normalize(left), DomainUnits.Normalize(right), StringComparison.Ordinal);
}

/// <summary>Every chapter of a context's files by its reference, so a reference
/// one chapter writes reads as the heading of the chapter it names.</summary>
internal sealed class DomainChapterIndex
{
    private readonly Dictionary<string, string> _titles;
    private readonly Dictionary<string, DomainChapter> _chapters;
    private readonly string _prefix;

    private DomainChapterIndex(Dictionary<string, string> titles, Dictionary<string, DomainChapter> chapters, string prefix) =>
        (_titles, _chapters, _prefix) = (titles, chapters, prefix);

    public static DomainChapterIndex Of(IEnumerable<DomainChapterFile> files)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var chapters = new Dictionary<string, DomainChapter>(StringComparer.Ordinal);
        string? prefix = null;
        foreach (var file in files)
        {
            prefix ??= PrefixOf(file.Path);
            titles.TryAdd(DomainUnits.Normalize(file.Path), file.Title);
            foreach (var chapter in file.AllChapters())
            {
                var reference = DomainUnits.Normalize(file.ReferenceTo(chapter));
                titles.TryAdd(reference, DomainUnits.RequirementTitle(chapter.Title));
                chapters.TryAdd(reference, chapter);
            }
        }
        return new DomainChapterIndex(titles, chapters, prefix ?? string.Empty);
    }

    /// <summary>The chapter <paramref name="reference"/> names, or
    /// <see langword="null"/> where the files read do not hold it.</summary>
    public DomainChapter? Chapter(string reference) => _chapters.GetValueOrDefault(reference);

    /// <summary>The domain folder as <paramref name="path"/> spells it:
    /// <c>.devbook/domain/</c> or <c>.domain/</c>, or nothing.</summary>
    private static string PrefixOf(string path)
    {
        var text = path.Replace('\\', '/').TrimStart('/');
        foreach (var prefix in new[] { ".devbook/domain/", ".domain/" })
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return text[..prefix.Length];
        }
        return string.Empty;
    }

    /// <summary>A reference beneath the domain folder, spelled as the context's
    /// files are; one outside it — <c>.devbook/arc42/…</c> — as it is.</summary>
    public string Spell(string reference) => reference.StartsWith('.') ? reference : _prefix + reference;

    /// <summary>The chapter <paramref name="reference"/> names: its heading when
    /// the context holds it, else its anchor — or its file's name — in words.</summary>
    public DomainNamedChapter Name(string reference) =>
        _titles.TryGetValue(reference, out var title) && title.Length > 0
            ? new DomainNamedChapter(title, Spell(reference), Known: true)
            : new DomainNamedChapter(Words(reference), Spell(reference), Known: false);

    /// <summary>A reference's anchor — or its file's name — in words:
    /// <c>quote-validity</c> reads <c>Quote validity</c>.</summary>
    internal static string Words(string reference)
    {
        var hash = reference.IndexOf('#');
        var text = hash >= 0 ? reference[(hash + 1)..] : reference;
        if (hash < 0)
        {
            var slash = text.LastIndexOf('/');
            if (slash >= 0) text = text[(slash + 1)..];
            if (text.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) text = text[..^3];
        }
        text = text.Replace('-', ' ').Replace('.', ' ').Trim();
        return text.Length == 0 ? reference : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
