namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A bounded context listed by unit, as the Domain view reads it (local ADR
/// 0047, "The menu follows the reading order" and "A split file is a child of its
/// kind").
/// <para>
/// The kinds come first, in the devbook reading order, each one row: Domain,
/// Actors, Features, Skills, Requirements, Model. A split file
/// <c>&lt;kind&gt;.&lt;name&gt;.md</c> is a child of its kind's row, and each further
/// dot nests it one level deeper — <c>features.producten.budgetbeheer.md</c> under
/// <c>features.producten.md</c>. A kind, or a split, with no file of its own is a
/// row that only opens its children. The files shown on another page draw no
/// row: <c>domain*.invariants.md</c> is Always true and <c>dependencies.md</c> is
/// the neighbours atop its context's page (a <c>*.demo.html</c> never reaches the
/// menu, which lists Markdown only). The <c>assets</c> folder draws no row either:
/// it holds the images the chapters show, not a page, and the board draws none.
/// Every other page — a legacy <c>flow.md</c> among them, since devbook contract
/// 37 retired it — and every folder, follows the kinds in the order the rail has
/// always given them.
/// </para>
/// <para>
/// A kind's row is labelled by its base file's heading — Fincent's
/// <c>actors.md</c> is "Actoren" — and counts the
/// rows under it. A heading that only repeats the context's name, as every
/// chapter of an unsplit Backlog context does, says nothing about the kind, so
/// that row keeps the kind's own name, as it does with no database.
/// </para>
/// <para>
/// Derived from the file names alone, as the rest of the rail is. A split row is
/// labelled by its heading as the devbook database outline recorded it, and by
/// its last name segment, sentence-cased, where there is no database or the
/// chapter moved since it was built — the menu never opens a chapter to find one.
/// </para>
/// </summary>
public sealed partial class DevbookMenu
{
    /// <summary>The kinds a context is read by, in reading order, with the label
    /// each one's row carries. A context has Features or Skills, so the two sit
    /// side by side.</summary>
    private static readonly (string Prefix, string Label)[] DomainUnitKinds =
    [
        ("domain", "Domain"),
        ("actors", "Actors"),
        ("features", "Features"),
        ("skills", "Skills"),
        ("requirements", "Requirements"),
        ("model", "Model")
    ];

    /// <summary>The kinds a context is read by with the Behaviour view on
    /// (<c>.devbook/domain/devbook/context.md#behaviour-view</c>): Features and
    /// Requirements fold into one Behaviour row, in the Features position.</summary>
    private static readonly (string Prefix, string Label)[] BehaviourUnitKinds =
    [
        ("domain", "Domain"),
        ("actors", "Actors"),
        (BehaviourKind, "Behaviour"),
        ("skills", "Skills"),
        ("model", "Model")
    ];

    /// <summary>The kinds the Behaviour row stands for, in the order it reads them.</summary>
    internal static readonly IReadOnlyList<string> BehaviourKinds = ["features", "requirements"];

    private const string BehaviourKind = "behaviour";

    /// <summary>The last segment of a context's Behaviour row path. The row has no
    /// file behind it, so its path is made up — <c>tasks/@behaviour</c> — and no
    /// devbook file or folder name starts with <c>@</c>, so it is none the context
    /// holds.</summary>
    public const string BehaviourRowName = "@behaviour";

    /// <summary>The Behaviour row's path for a context: <c>tasks/@behaviour</c>.</summary>
    public static string BehaviourRowPath(string context) => $"{context.TrimEnd('/')}/{BehaviourRowName}";

    /// <summary>Whether a Domain path is a context's Behaviour row.</summary>
    public static bool IsBehaviourRowPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var normalized = path.Replace('\\', '/').Trim('/');
        var slash = normalized.LastIndexOf('/');
        return slash > 0 && string.Equals(normalized[(slash + 1)..], BehaviourRowName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The context a Behaviour row path is in: <c>tasks</c> for
    /// <c>tasks/@behaviour</c>; null for any other path.</summary>
    public static string? BehaviourRowContext(string? path) =>
        IsBehaviourRowPath(path) ? path!.Replace('\\', '/').Trim('/')[..^(BehaviourRowName.Length + 1)] : null;

    /// <summary>The kind of the Behaviour row a file stands for — <c>features</c> for
    /// <c>features.plan.md</c> — or null for any other file.</summary>
    internal static string? BehaviourKindOf(string path)
    {
        var name = path.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var stem = name[..^".md".Length];
        return BehaviourKinds.FirstOrDefault(kind => IsOfKind(stem, kind));
    }

    /// <summary>Whether a file stem is of a kind: the kind's own file, or a split of it.</summary>
    private static bool IsOfKind(string stem, string kind) =>
        string.Equals(stem, kind, StringComparison.OrdinalIgnoreCase)
        || stem.StartsWith(kind + ".", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="directory"/> is a bounded context: a
    /// directory directly under the Domain folder.</summary>
    private static bool IsBoundedContextDirectory(string root, string directory) =>
        string.Equals(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(directory)),
            Path.TrimEndingDirectorySeparator(root),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder of a context that draws no row: its images, which
    /// the chapters show rather than the menu.</summary>
    private const string AssetsFolder = "assets";

    /// <summary>A file the view shows on another file's page rather than as a
    /// row: an invariants subpage (Always true) or the context's dependencies
    /// (the neighbours atop the context's page).</summary>
    private static bool ShowsOnAnotherPage(string fileName) =>
        DomainDevbookStore.IsInvariantsSubpage(fileName)
        || string.Equals(fileName, "dependencies.md", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<DevbookMenuNode> ContextUnits(
        string root,
        string directory,
        string areaKey,
        DevbookMenuOutline outline,
        List<(string DiskPath, DevbookMenuNode Node)> directories,
        List<(string DiskPath, DevbookMenuNode Node)> files,
        bool behaviourView)
    {
        var relativeDirectory = RelativeDirectory(root, directory);
        var listed = files.Where(file => !ShowsOnAnotherPage(Path.GetFileName(file.DiskPath))).ToList();

        // One row per file stem: `features.producten` for features.producten.md.
        var byStem = new Dictionary<string, (string DiskPath, DevbookMenuNode Node)>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in listed) byStem.TryAdd(Path.GetFileNameWithoutExtension(file.DiskPath), file);

        var units = new List<DevbookMenuNode>();
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (prefix, label) in behaviourView ? BehaviourUnitKinds : DomainUnitKinds)
        {
            // One row for every features and requirements file, split or not: the
            // page reads them all, so the row has no children and counts none.
            if (prefix == BehaviourKind)
            {
                var behaviour = byStem.Keys.Where(stem => BehaviourKinds.Any(kind => IsOfKind(stem, kind))).ToList();
                if (behaviour.Count == 0) continue;

                claimed.UnionWith(behaviour);
                var rowPath = BehaviourRowPath(RelativePath(root, directory));
                units.Add(new DevbookMenuNode(rowPath.ToLowerInvariant(), label, rowPath, DevbookMenuNodeKind.File, areaKey, [], true));
                continue;
            }

            var stems = byStem.Keys
                .Where(stem => IsOfKind(stem, prefix))
                .ToList();
            if (stems.Count == 0) continue;

            claimed.UnionWith(stems);
            var row = UnitRow(prefix, KindLabel(prefix, label), stems);
            units.Add(row with { Count = row.HasChildren ? row.Children.Count : null });
        }

        var others = directories
            .Where(entry => !string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.DiskPath)), AssetsFolder, StringComparison.OrdinalIgnoreCase))
            .Concat(listed.Where(file => !claimed.Contains(Path.GetFileNameWithoutExtension(file.DiskPath))))
            .ToList();
        var names = others.Select(entry => Path.GetFileName(entry.DiskPath)).ToList();

        return
        [
            .. units,
            .. Label(
                Order(
                    others,
                    outline.Order(relativeDirectory, names),
                    outline.RootDocument(relativeDirectory, names),
                    areaKey,
                    root,
                    directory),
                outline,
                relativeDirectory)
        ];

        // The row for one stem, its children the stems one dot longer that start
        // with it — made up where a deeper split has no parent file of its own.
        DevbookMenuNode UnitRow(string stem, string? kindLabel, IReadOnlyList<string> descendants)
        {
            var children = descendants
                .Where(other => other.Length > stem.Length + 1
                    && other.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase))
                .Select(other => stem + "." + other[(stem.Length + 1)..].Split('.')[0])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(child => UnitRow(child, null, descendants))
                .ToList();

            if (byStem.TryGetValue(stem, out var file))
            {
                return file.Node with
                {
                    Label = kindLabel ?? Heading(Path.GetFileName(file.DiskPath), stem),
                    Children = children
                };
            }

            // No file behind the row: it carries a path no panel opens, so a click
            // only opens and closes its children.
            // Keyed apart from a real folder of the same name, which the pane
            // would otherwise open and close together with this row.
            var path = RelativePath(root, directory) + "/" + stem;
            return new DevbookMenuNode(
                path.ToLowerInvariant() + "#unit",
                kindLabel ?? SentenceCase(LastSegment(stem)),
                path,
                DevbookMenuNodeKind.Folder,
                areaKey,
                children,
                true);
        }

        // The base file's heading, unless it only names the context.
        string KindLabel(string prefix, string label) =>
            byStem.ContainsKey(prefix) && outline.TryKindHeading(relativeDirectory, prefix + ".md", out var heading)
                ? heading
                : label;

        string Heading(string fileName, string stem) =>
            outline.TryHeading(relativeDirectory, fileName, out var heading)
                ? heading
                : SentenceCase(LastSegment(stem));
    }

    /// <summary>
    /// The rows a Domain path is shown on when the menu lists by unit and the path
    /// has no row of its own, nearest first: an invariants subpage on its domain
    /// page (<c>tasks/domain.order.invariants.md</c> on <c>tasks/domain.order.md</c>),
    /// <c>dependencies.md</c> on its context's row, and a features or requirements
    /// file on its context's Behaviour row — the host the pane looks for only when
    /// the file draws no row, which is while the Behaviour view is on. Empty for any
    /// other path. A reference into one of those files, or a selection made under
    /// the flat list, lands on the page it shows on rather than nowhere.
    /// </summary>
    public static IReadOnlyList<string> DomainUnitHosts(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var path = relativePath.Replace('\\', '/');
        var slash = path.LastIndexOf('/');
        if (slash <= 0) return [];

        var context = path[..slash];
        var name = path[(slash + 1)..];

        if (DomainDevbookStore.IsInvariantsSubpage(name))
        {
            return [context + "/" + name[..^".invariants.md".Length] + ".md"];
        }

        if (string.Equals(name, "dependencies.md", StringComparison.OrdinalIgnoreCase)) return [context + "/context.md", context];

        return BehaviourKindOf(name) is not null
            ? [BehaviourRowPath(context)]
            : [];
    }

    private static string LastSegment(string stem) => stem[(stem.LastIndexOf('.') + 1)..];

    /// <summary>A name segment as a heading is usually written:
    /// <c>afspraken-beheren</c> is "Afspraken beheren".</summary>
    private static string SentenceCase(string segment)
    {
        var words = segment.Replace('_', ' ').Replace('-', ' ').Trim();
        return words.Length == 0 ? segment : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
