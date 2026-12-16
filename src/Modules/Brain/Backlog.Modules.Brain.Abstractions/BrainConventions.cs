using System.Text.RegularExpressions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// The Brain's own convention: which areas it has (local ADR 0026 §2). Each area
/// is one top folder of the Brain and one tab of the pane, and the areas come in
/// two groups.
///
/// <list type="number">
/// <item><b>Declared areas first</b>, in the order the <c>CONVENTIONS.md</c> at
/// the Brain's root writes them under a heading named <c>Areas</c>, at any level —
/// or the PARA set (<see cref="Para"/>) when it declares none or there is no file.
/// A declared area stays an area while its folder is empty or missing, so a
/// capture always has a target.</item>
/// <item><b>Discovered areas after them</b>: every other top folder that is one
/// plain segment (<see cref="IsAreaFolder"/>) and holds a <c>.md</c> note at any
/// depth outside its dot sub-folders, ordered by folder name, ordinal and
/// case-insensitive, named after the folder (<see cref="NameFor"/>), with no
/// <c>Holds</c>.</item>
/// </list>
///
/// <para>A folder the same file lists under a heading named <c>Ignore</c> is never
/// an area, even when <c>Areas</c> declares it; nor is a dot-folder. Markdown at
/// the Brain's root belongs to no area. Both sections take a table whose columns
/// include <c>Folder</c> — <c>Areas</c> also reads <c>Area</c> or <c>Name</c>,
/// <c>Holds</c> and <c>Order</c>, the shape the template <b>Create conventions</b>
/// writes (<c>BrainConventionTemplate</c>) — or a list:</para>
///
/// <code>
/// ## Areas
///
/// | Area     | Folder   |
/// |----------|----------|
/// | Inbox    | _inbox   |
/// | Projects | projects |
///
/// - Inbox — `_inbox`
/// - `projects`
/// - people
///
/// ## Ignore
///
/// - `_templates`
/// </code>
///
/// <para>A list item names its folder in backticks, or is the folder when it has
/// no backticks; the text before the backticks, without its dash, is the area's
/// name. An area with no name is named after its folder. The order is the order
/// written, unless a table's <c>Order</c> column numbers the rows. A folder that
/// is not one plain segment — a path, <c>..</c>, a dot-folder — is skipped, and
/// so is a folder listed twice, whatever its case.</para>
///
/// <para>Finding the discovered areas lists folders and file names and never
/// opens a file, so a OneDrive placeholder counts by its name and is not
/// downloaded. <see cref="Hidden(string?)"/> answers the folders <b>Show hidden</b>
/// brings back as tabs — the ignored ones and the dot-folders — which stay out of
/// every area, search and the database.</para>
///
/// <para>This is the one reader of the file in the app: the database builder, the
/// Brain folder source and <b>Create conventions</b> all ask it.
/// <c>tools/devbook/brain.mjs</c> reads the same file and the same folders the
/// same way for the Node writer, and <c>DevbookBuilderParityTests</c> holds the
/// two together on a Brain fixture.</para>
/// </summary>
public static partial class BrainConventions
{
    /// <summary>
    /// A declared area is a distinct folder of one plain segment: a path, <c>..</c>, a
    /// dot-folder or a second spelling of a folder already kept, whatever its case, is
    /// skipped. Asked by <see cref="Declared"/> of each candidate against the folders
    /// it kept so far (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079).
    /// </summary>
    public static readonly Guard<(string? Folder, IReadOnlySet<string> Kept)> AreaIsOnePlainFolderDeclaredOnce =
        Rule.Guard<(string? Folder, IReadOnlySet<string> Kept)>(
            "brain.knowledge-note.area-is-one-plain-folder-declared-once",
            candidate => IsAreaFolder(candidate.Folder) && !candidate.Kept.Contains(candidate.Folder!),
            candidate => $"`{candidate.Folder}` is not one plain folder, or is declared already.");

    /// <summary>
    /// The declared areas keep the order <c>CONVENTIONS.md</c> writes them in, unless a
    /// table's <c>Order</c> column numbers them: then the numbered rows come first by
    /// number and the rest follow as written. The effect is that sort, in <see cref="Declared"/>.
    /// </summary>
    public static readonly Effect DeclaredAreasKeepTheirOrder =
        Rule.Effect("brain.knowledge-note.declared-areas-keep-their-order");

    /// <summary>
    /// Every undeclared, unignored top folder of one plain segment holding a note is an
    /// area, listed after the declared ones by folder name. The effect adds them, in
    /// <see cref="Resolve"/>.
    /// </summary>
    public static readonly Effect DiscoveredAreasFollowTheDeclaredOnes =
        Rule.Effect("brain.knowledge-note.discovered-areas-follow-the-declared-ones");

    /// <summary>
    /// A folder <c>CONVENTIONS.md</c> lists under <c>## Ignore</c>, matched
    /// case-insensitively, is never an area, even when <c>## Areas</c> declares it.
    /// Asked by <see cref="Resolve"/> of every declared area and every top folder.
    /// </summary>
    public static readonly Guard<(string Folder, IReadOnlySet<string> Ignored)> IgnoredFolderIsNeverAnArea =
        Rule.Guard<(string Folder, IReadOnlySet<string> Ignored)>(
            "brain.knowledge-note.ignored-folder-is-never-an-area",
            candidate => !candidate.Ignored.Contains(candidate.Folder),
            candidate => $"`{candidate.Folder}` is listed under Ignore, so it is no area.");

    /// <summary>
    /// A declared area whose folder is on disk in another case, or with a <c>_</c> or <c>-</c>
    /// at either end, takes that folder, so it is one area and one tab, not two
    /// (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079). The effect is the
    /// declared area taking the present folder that reads the same (<see cref="SameArea"/>),
    /// in <see cref="Resolve"/>.
    /// </summary>
    public static readonly Effect OneAreaFolderIsOneTab =
        Rule.Effect("brain.knowledge-note.one-area-folder-is-one-tab");

    /// <summary>The file at the Brain's root that declares its areas.</summary>
    public const string FileName = "CONVENTIONS.md";

    /// <summary>The key the Brain resolves under through Devbook's folder source
    /// (<c>IDevbookFolderSource</c>).</summary>
    public const string FolderKey = "brain";

    /// <summary>What the Brain's one folder, and every location it resolves to, is
    /// labelled — the word <c>BrainScope.Name</c> puts a scope into, spelt here as
    /// a constant so a folder setting and a location can carry it.</summary>
    public const string ScopeLabel = "Brain";

    /// <summary>The heading the areas are declared under.</summary>
    public const string AreasHeading = "Areas";

    /// <summary>The heading the folders that are never areas are listed under.</summary>
    public const string IgnoreHeading = "Ignore";

    /// <summary>The folders a Brain ignores while its <c>CONVENTIONS.md</c> has no
    /// <c>Ignore</c> section, or there is no file: the note templates' folder,
    /// which is the Brain's setup and never a tab, and <c>archive/processed</c>,
    /// where filing moves an original once its typed copy exists, so a filed note
    /// is never counted twice — what the shipped convention's <c>Ignore</c> lists
    /// (<see cref="IgnoredOrDefault"/>).</summary>
    public static IReadOnlyList<string> DefaultIgnored { get; } = ["_templates", "archive/processed"];

    /// <summary>The heading the lens folders are listed under (local ADR 0076 §2).</summary>
    public const string LensHeading = "Lens";

    /// <summary>The heading the collections are declared under (local ADR 0076 §3).</summary>
    public const string CollectionsHeading = "Collections";

    /// <summary>The collections a Brain has when its <c>CONVENTIONS.md</c>
    /// declares none — the five the shipped template declares (local ADR 0076 §3).</summary>
    public static IReadOnlyList<BrainCollection> DefaultCollections { get; } =
    [
        new("Journal", "journal", true),
        new("People", "person", false),
        new("Meetings", "meeting-note", true),
        new("Books", "book", false),
        new("Events", "conference-session", true)
    ];

    /// <summary>The PARA set, in its reading order: the areas a Brain has when it
    /// declares none — Inbox, Projects, Areas, Resources, Someday, Archive. People
    /// and the journal are collections, not areas (local ADR 0076 §3).</summary>
    public static IReadOnlyList<BrainArea> Para { get; } =
    [
        new("Inbox", "_inbox", 1, "Notes not yet filed; where a capture lands."),
        new("Projects", "projects", 2, "Active work with a goal and a deadline."),
        new("Areas", "areas", 3, "Ongoing responsibilities without a deadline."),
        new("Resources", "resources", 4, "Reference material and collected knowledge."),
        new("Someday", "someday", 5, "Possibilities not committed to."),
        new("Archive", "archive", 6, "Inactive notes kept for future search.")
    ];

    /// <summary>
    /// The areas of the Brain at <paramref name="brainRoot"/>, in tab order: the
    /// ones its <c>CONVENTIONS.md</c> declares — the PARA set when the file is
    /// missing, unreadable or declares none — then every other top folder holding
    /// a note, minus the ignored folders (<see cref="Resolve"/>). One listing of
    /// the Brain's root and, per candidate folder, a walk of names that stops at
    /// the first note. Never throws.
    /// </summary>
    public static IReadOnlyList<BrainArea> Read(string? brainRoot)
    {
        if (string.IsNullOrWhiteSpace(brainRoot)) return Para;

        var markdown = ReadConventions(brainRoot);
        return Resolve(Declared(markdown), IgnoredOrDefault(markdown), TopFolders(brainRoot), folder => HoldsNote(System.IO.Path.Combine(brainRoot, folder)));
    }

    /// <summary>
    /// The areas, from what <see cref="Read"/> finds on disk: <paramref name="declared"/>
    /// (or the PARA set when it is empty) in their order, then every folder of
    /// <paramref name="topFolders"/> that can be an area, is neither declared nor
    /// ignored, and <paramref name="holdsNote"/> — by folder name, ordinal and
    /// case-insensitive, named after the folder. A folder in
    /// <paramref name="ignored"/> is never an area, declared or not, so ignoring
    /// every declared area leaves none rather than bringing the PARA set back.
    /// Folders compare case-insensitively throughout, and only a discovered
    /// candidate is ever probed. A declared area whose folder is missing takes a
    /// top folder that reads the same — case aside, and the <c>_</c> or <c>-</c> at
    /// either end (<see cref="SameArea"/>) — so <c>_archive</c> on disk is the
    /// PARA Archive, not a second Archive tab. Orders run from 1. Nothing declared,
    /// ignored or discovered answers <see cref="Para"/> itself.
    /// </summary>
    public static IReadOnlyList<BrainArea> Resolve(
        IReadOnlyList<BrainArea> declared,
        IReadOnlyCollection<string> ignored,
        IEnumerable<string> topFolders,
        Func<string, bool> holdsNote)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(ignored);
        ArgumentNullException.ThrowIfNull(topFolders);
        ArgumentNullException.ThrowIfNull(holdsNote);

        var leading = declared.Count > 0 ? declared : Para;
        var skipped = new HashSet<string>(ignored, StringComparer.OrdinalIgnoreCase);
        var present = topFolders
            .Where(folder => IsAreaFolder(folder) && IgnoredFolderIsNeverAnArea.Check((folder, skipped)))
            .Distinct(StringComparer.Ordinal)
            .Order(FolderOrder)
            .ToList();
        var named = new HashSet<string>(leading.Select(area => area.Folder), StringComparer.OrdinalIgnoreCase);

        // One area is one tab, whatever its folder's case or a leading `_`: a
        // declared area whose folder is not on disk takes the folder that is and
        // reads the same — `_archive` for `archive` — rather than leaving that one
        // to become a second tab of the same name.
        var kept = new List<BrainArea>();
        foreach (var area in leading.Where(area => IgnoredFolderIsNeverAnArea.Check((area.Folder, skipped))))
        {
            var folder = OneAreaFolderIsOneTab.Apply<string?, (BrainArea Area, List<string> Present, HashSet<string> Named)>(
                null, (area, present, named), static (_, on) =>
                    on.Present.Any(candidate => string.Equals(candidate, on.Area.Folder, StringComparison.OrdinalIgnoreCase))
                        ? null
                        : on.Present.FirstOrDefault(candidate => !on.Named.Contains(candidate) && SameArea(candidate, on.Area.Folder)));
            if (folder is not null) named.Add(folder);
            kept.Add(folder is null ? area : area with { Folder = folder });
        }

        var discovered = present
            .Where(folder => named.Add(folder))
            .Where(holdsNote)
            .ToList();

        if (declared.Count == 0 && discovered.Count == 0 && kept.SequenceEqual(Para)) return Para;

        var areas = new List<BrainArea>(kept.Count + discovered.Count);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var area in kept)
        {
            names.Add(area.Name);
            areas.Add(area with { Order = areas.Count + 1 });
        }

        DiscoveredAreasFollowTheDeclaredOnes.Apply(areas, (discovered, names), static (list, found) =>
        {
            foreach (var folder in found.discovered)
            {
                // Two folders on disk that read as one name — `archive` and `_archive`
                // both there — keep two tabs, the second named by its folder as written.
                var name = NameFor(folder);
                list.Add(new BrainArea(found.names.Add(name) ? name : folder, folder, list.Count + 1));
            }
        });

        return areas;
    }

    /// <summary>The folders the <c>CONVENTIONS.md</c> of the Brain at
    /// <paramref name="brainRoot"/> lists under <c>Ignore</c>, or
    /// <see cref="DefaultIgnored"/> without that section (<see cref="IgnoredOrDefault"/>):
    /// one read of that file, no listing. Empty while no folder is given. Never throws.</summary>
    public static IReadOnlyList<string> ReadIgnored(string? brainRoot) =>
        string.IsNullOrWhiteSpace(brainRoot) ? [] : IgnoredOrDefault(ReadConventions(brainRoot));

    /// <summary>
    /// The folders of the Brain at <paramref name="brainRoot"/> that <b>Show
    /// hidden</b> brings back as tabs (<see cref="Hidden(IReadOnlyCollection{string}, IEnumerable{string})"/>):
    /// the ignored ones and the dot-folders there now. Empty while no folder is
    /// given or it is missing. Never throws.
    /// </summary>
    public static IReadOnlyList<BrainArea> Hidden(string? brainRoot)
    {
        if (string.IsNullOrWhiteSpace(brainRoot)) return [];

        return Hidden(IgnoredOrDefault(ReadConventions(brainRoot)), TopFolders(brainRoot));
    }

    /// <summary>
    /// The hidden folders among <paramref name="topFolders"/>: each one
    /// <paramref name="ignored"/> names, case-insensitively, and each dot-folder,
    /// by folder name as the discovered areas are ordered, named after the folder
    /// without its dot — <c>.obsidian</c> reads Obsidian — with orders from 1.
    /// Never an area: search and the database leave them out.
    /// </summary>
    public static IReadOnlyList<BrainArea> Hidden(IReadOnlyCollection<string> ignored, IEnumerable<string> topFolders)
    {
        ArgumentNullException.ThrowIfNull(ignored);
        ArgumentNullException.ThrowIfNull(topFolders);

        var skipped = new HashSet<string>(ignored, StringComparer.OrdinalIgnoreCase);
        return
        [
            .. topFolders
                .Where(folder => !string.IsNullOrWhiteSpace(folder) && (folder.StartsWith('.') || skipped.Contains(folder)))
                .Distinct(StringComparer.Ordinal)
                .Order(FolderOrder)
                .Select((folder, index) => new BrainArea(NameFor(folder.TrimStart('.') is { Length: > 0 } bare ? bare : folder), folder, index + 1))
        ];
    }

    /// <summary>
    /// Whether <paramref name="area"/> holds dated entries, which read newest
    /// first: the PARA <c>journal</c> folder under any declaration, or an area
    /// whose <c>Holds</c> line in <c>CONVENTIONS.md</c> says <i>dated</i>.
    /// </summary>
    public static bool IsDated(BrainArea area)
    {
        ArgumentNullException.ThrowIfNull(area);
        return string.Equals(area.Folder, "journal", StringComparison.OrdinalIgnoreCase)
               || DatedWord().IsMatch(area.Holds);
    }

    /// <summary>The areas <paramref name="markdown"/> declares, or the PARA set
    /// when it declares none.</summary>
    public static IReadOnlyList<BrainArea> Parse(string? markdown)
    {
        var declared = Declared(markdown);
        return declared.Count > 0 ? declared : Para;
    }

    /// <summary>The areas <paramref name="markdown"/> declares, in order, and
    /// nothing else: empty when it declares none. No folder on disk is asked —
    /// what <b>Create conventions</b> scaffolds, and the base <see cref="Resolve"/>
    /// adds the discovered areas to.</summary>
    public static IReadOnlyList<BrainArea> Declared(string? markdown)
    {
        var areas = new List<BrainArea>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var position = 0;
        IEnumerable<(string? Name, string Folder, long? Order, string Holds, int Index)> written =
            Section(markdown, AreasHeading)
                .Select((candidate, index) => (candidate.Name, candidate.Folder, candidate.Order, candidate.Holds, Index: index));
        var ordered = DeclaredAreasKeepTheirOrder.Apply(written, 0, static (rows, _) => rows
            .OrderBy(candidate => candidate.Order ?? long.MaxValue)
            .ThenBy(candidate => candidate.Index));

        foreach (var (name, folder, _, holds, _) in ordered)
        {
            if (!AreaIsOnePlainFolderDeclaredOnce.Check((folder, seen))) continue;
            seen.Add(folder);
            areas.Add(new BrainArea(string.IsNullOrWhiteSpace(name) ? NameFor(folder) : name.Trim(), folder, ++position, holds));
        }

        return areas;
    }

    /// <summary>
    /// The folders <paramref name="markdown"/> lists under its <c>Ignore</c>
    /// heading, in the order written: list items that name the folder in
    /// backticks or bare, as <c>Areas</c> takes them, or a table's <c>Folder</c>
    /// column. A folder that is not one plain segment is skipped, and one listed
    /// twice, whatever its case, counts once. Empty when there is no such section.
    /// </summary>
    public static IReadOnlyList<string> Ignored(string? markdown)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return [.. Section(markdown, IgnoreHeading).Select(candidate => candidate.Folder).Where(folder => IsAreaFolder(folder) && seen.Add(folder))];
    }

    /// <summary>
    /// The folders the Brain ignores: what <paramref name="markdown"/>'s
    /// <c>Ignore</c> section lists (<see cref="Ignored"/>), even nothing, or
    /// <see cref="DefaultIgnored"/> when it has no such section — a missing file
    /// included. A section the person wrote is theirs, an empty one too.
    /// </summary>
    public static IReadOnlyList<string> IgnoredOrDefault(string? markdown) =>
        HasSection(markdown, IgnoreHeading) ? Ignored(markdown) : DefaultIgnored;

    /// <summary>
    /// The deeper folders <paramref name="markdown"/> lists under <c>Ignore</c> —
    /// <c>archive/processed</c> — as paths from the Brain's root with <c>/</c>
    /// between segments, each segment one plain folder name. They are no tab's:
    /// the pane leaves them out of the tab they sit in, and a collection leaves
    /// their notes out. A top folder is <see cref="Ignored"/>'s. Without an
    /// <c>Ignore</c> section they are <see cref="DefaultIgnored"/>'s.
    /// </summary>
    public static IReadOnlyList<string> IgnoredPaths(string? markdown)
    {
        var listed = HasSection(markdown, IgnoreHeading)
            ? Section(markdown, IgnoreHeading).Select(candidate => candidate.Folder)
            : DefaultIgnored;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        foreach (var folder in listed)
        {
            var segments = folder.Replace('\\', '/').Trim('/').Split('/');
            if (segments.Length < 2 || !segments.All(IsAreaFolder)) continue;

            var path = string.Join('/', segments);
            if (seen.Add(path)) paths.Add(path);
        }

        return paths;
    }

    /// <summary>The lens folders the Brain at <paramref name="brainRoot"/> lists
    /// (<see cref="Lens(string)"/>); none while no folder is set or its
    /// <c>CONVENTIONS.md</c> cannot be read. Never throws.</summary>
    public static IReadOnlyList<BrainLensFolder> ReadLens(string? brainRoot) =>
        string.IsNullOrWhiteSpace(brainRoot) ? [] : Lens(ReadConventions(brainRoot));

    /// <summary>
    /// The lens folders <paramref name="markdown"/> lists under <c>Lens</c>
    /// (local ADR 0076 §2): a table with a <c>Folder</c> column and a <c>Life</c>
    /// column reading <c>work</c> or <c>personal</c>. A row with another life, or
    /// a folder that is not one plain segment, is skipped; a folder listed twice
    /// counts once. Empty when there is no such section or it has no rows — a
    /// Brain has no lens folder it did not list.
    /// </summary>
    public static IReadOnlyList<BrainLensFolder> Lens(string? markdown)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lens = new List<BrainLensFolder>();
        foreach (var row in TableRows(markdown, LensHeading))
        {
            var folder = row.GetValueOrDefault("folder");
            var life = row.GetValueOrDefault("life")?.Trim().ToLowerInvariant();
            if (!IsAreaFolder(folder) || life is not (BrainLensFolder.Work or BrainLensFolder.Personal) || !seen.Add(folder!)) continue;
            lens.Add(new BrainLensFolder(folder!, life));
        }

        return lens;
    }

    /// <summary>
    /// The collections <paramref name="markdown"/> declares under
    /// <c>Collections</c> (local ADR 0076 §3), in the order written: a table with
    /// a <c>Collection</c> (or <c>Name</c>) column, a <c>Type</c> column and a
    /// <c>Dated</c> column reading <c>yes</c> for a collection that lists newest
    /// first. A row without a type is skipped, one without a name is named after
    /// its type, and a type or a name declared twice counts once.
    /// <see cref="DefaultCollections"/> when there is no such section; a section
    /// with no row declares none, which is how a Brain turns the defaults off.
    /// </summary>
    public static IReadOnlyList<BrainCollection> Collections(string? markdown)
    {
        if (!HasSection(markdown, CollectionsHeading)) return DefaultCollections;

        var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var collections = new List<BrainCollection>();
        foreach (var row in TableRows(markdown, CollectionsHeading))
        {
            var type = row.GetValueOrDefault("type")?.Trim();
            if (string.IsNullOrEmpty(type) || type.Any(char.IsWhiteSpace)) continue;

            var name = (row.GetValueOrDefault("collection") ?? row.GetValueOrDefault("name"))?.Trim();
            if (string.IsNullOrEmpty(name)) name = NameFor(type);
            if (!types.Add(type) || !names.Add(name)) continue;

            var dated = row.GetValueOrDefault("dated")?.Trim().ToLowerInvariant() is "yes" or "y" or "true" or "dated";
            collections.Add(new BrainCollection(name, type, dated));
        }

        return collections;
    }

    /// <summary>
    /// The types a note's <c>type</c> names, as the Brain database stores it: one
    /// value, or a list — <c>type: [book, x]</c> is held as <c>book,x</c> — each
    /// trimmed, brackets and quotes dropped. Empty for none.
    /// </summary>
    public static IReadOnlyList<string> TypesOf(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return [];

        return
        [
            .. kind.Trim().TrimStart('[').TrimEnd(']')
                .Split(',')
                .Select(value => value.Trim().Trim('"', '\'').Trim())
                .Where(value => value.Length > 0)
        ];
    }

    /// <summary>Whether a note whose <c>type</c> is <paramref name="kind"/>
    /// (<see cref="TypesOf"/>) belongs to the collection of
    /// <paramref name="type"/>: one of its values names it, ignoring case.</summary>
    public static bool HasType(string? kind, string type) =>
        TypesOf(kind).Contains(type, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The collections a Brain whose <c>CONVENTIONS.md</c> reads
    /// <paramref name="markdown"/> has, as <see cref="ReadLayout"/> lays them out:
    /// <see cref="DefaultCollections"/> itself for a Brain on the PARA set
    /// declaring none; for one declaring its own areas, those it declares — none
    /// until it does, so a convention written before collections keeps its tabs.
    /// An empty <c>Collections</c> section declares none, either way.
    /// </summary>
    public static IReadOnlyList<BrainCollection> LayoutCollections(string? markdown) =>
        Declared(markdown).Count == 0 || HasSection(markdown, CollectionsHeading) ? Collections(markdown) : [];

    /// <summary>
    /// How the Brain at <paramref name="brainRoot"/> lays out as tabs
    /// (<see cref="Arrange"/>): its areas (<see cref="Read"/>), its lens folders
    /// and its collections, from one read of its <c>CONVENTIONS.md</c> and a
    /// listing of each lens folder. The default collections come with the PARA
    /// set; a Brain declaring its own areas has the collections it declares. The
    /// PARA set and the default collections
    /// while no folder is set. Never throws.
    /// </summary>
    public static BrainLayout ReadLayout(string? brainRoot)
    {
        if (string.IsNullOrWhiteSpace(brainRoot)) return Arrange(Para, [], DefaultCollections, _ => []);

        var markdown = ReadConventions(brainRoot);
        var declared = Declared(markdown);
        var areas = Resolve(declared, IgnoredOrDefault(markdown), TopFolders(brainRoot), folder => HoldsNote(System.IO.Path.Combine(brainRoot, folder)));

        return Arrange(areas, Lens(markdown), LayoutCollections(markdown), folder => TopFolders(System.IO.Path.Combine(brainRoot, folder))) with
        {
            // A deeper ignored path follows its area onto the folder on disk:
            // `archive/processed` is `_archive/processed` where Archive is `_archive`.
            IgnoredPaths = [.. IgnoredPaths(markdown).Select(path => OnDisk(path, areas))]
        };
    }

    /// <summary>
    /// The tabs over <paramref name="areas"/> (local ADR 0076 §2 and §3):
    /// <list type="bullet">
    /// <item>a lens folder is no tab. Each of its first-level folders that names
    /// an area's folder (<see cref="SameArea"/>) merges into that area's tab —
    /// <c>Work/projects</c> into Projects — and the rest of it lists under the
    /// Areas tab, as a group named after the lens folder. A Brain with no Areas
    /// tab keeps the lens folder as a tab of its own, so no note goes
    /// unlisted.</item>
    /// <item>an area whose folder names a collection — <c>people</c> for People,
    /// <c>journal</c> for Journal — is that collection's folder rather than a tab
    /// of its own, so one kind is one tab.</item>
    /// </list>
    /// Collections follow the areas, in their declared order. Orders run from 1.
    /// </summary>
    /// <param name="subfolders">The first-level folders of a top folder, by its
    /// name.</param>
    public static BrainLayout Arrange(
        IReadOnlyList<BrainArea> areas,
        IReadOnlyList<BrainLensFolder> lens,
        IReadOnlyList<BrainCollection> collections,
        Func<string, IEnumerable<string>> subfolders)
    {
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(lens);
        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(subfolders);

        var lensFolders = new HashSet<string>(lens.Select(folder => folder.Folder), StringComparer.OrdinalIgnoreCase);
        var absorbed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var collectionTabs = new List<BrainCollectionTab>(collections.Count);
        foreach (var collection in collections)
        {
            var folder = areas.FirstOrDefault(area => !lensFolders.Contains(area.Folder) && !absorbed.Contains(area.Folder) && NamesCollection(area.Folder, collection))?.Folder;
            if (folder is not null) absorbed.Add(folder);
            collectionTabs.Add(new BrainCollectionTab(collection, folder));
        }

        var tabAreas = areas.Where(area => !lensFolders.Contains(area.Folder) && !absorbed.Contains(area.Folder)).ToList();
        var merged = tabAreas.ToDictionary(area => area.Folder, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);
        var groups = new List<BrainLensGroup>();
        var areasTab = tabAreas.FirstOrDefault(area => SameArea(area.Folder, "areas"));
        var ownTabs = new List<BrainArea>();

        foreach (var lensArea in areas.Where(area => lensFolders.Contains(area.Folder)))
        {
            if (areasTab is null)
            {
                ownTabs.Add(lensArea);
                continue;
            }

            var excluded = new List<string>();
            foreach (var child in subfolders(lensArea.Folder).Order(FolderOrder))
            {
                if (tabAreas.FirstOrDefault(area => SameArea(area.Folder, child)) is not { } target) continue;

                var path = lensArea.Folder + "/" + child;
                merged[target.Folder].Add(path);
                excluded.Add(path);
            }

            groups.Add(new BrainLensGroup(lensArea.Name, lensArea.Folder, excluded));
        }

        var tabs = new List<BrainAreaTab>(tabAreas.Count + ownTabs.Count);
        foreach (var area in tabAreas.Concat(ownTabs))
        {
            tabs.Add(new BrainAreaTab(
                area with { Order = tabs.Count + 1 },
                merged.TryGetValue(area.Folder, out var folders) ? folders : [],
                ReferenceEquals(area, areasTab) ? groups : []));
        }

        return new BrainLayout(tabs, collectionTabs, lens, []);
    }

    /// <summary>Every folder a section under <paramref name="headingName"/>
    /// names, as written: table rows with a <c>Folder</c> column and list items,
    /// outside code fences.</summary>
    private static List<(string? Name, string Folder, long? Order, string Holds)> Section(string? markdown, string headingName)
    {
        var candidates = new List<(string? Name, string Folder, long? Order, string Holds)>();
        string[]? header = null;

        foreach (var raw in SectionLines(markdown, headingName))
        {
            if (raw is null)
            {
                header = null;
                continue;
            }

            var line = raw.Trim();
            if (line.StartsWith('|'))
            {
                var cells = Cells(line);
                if (header is null)
                {
                    header = [.. cells.Select(cell => cell.ToLowerInvariant())];
                    continue;
                }

                if (IsDelimiterRow(cells)) continue;

                var folderColumn = Array.IndexOf(header, "folder");
                if (folderColumn < 0 || folderColumn >= cells.Length) continue;

                var nameColumn = Array.FindIndex(header, cell => cell is "area" or "name");
                var orderColumn = Array.IndexOf(header, "order");
                var holdsColumn = Array.IndexOf(header, "holds");
                long? order = orderColumn >= 0 && orderColumn < cells.Length && OrderNumber().IsMatch(cells[orderColumn])
                    ? long.Parse(cells[orderColumn], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture)
                    : null;

                candidates.Add((
                    nameColumn >= 0 && nameColumn < cells.Length ? cells[nameColumn] : null,
                    Unquote(cells[folderColumn]),
                    order,
                    holdsColumn >= 0 && holdsColumn < cells.Length ? cells[holdsColumn] : string.Empty));
                continue;
            }

            header = null;

            var item = ListItem().Match(raw);
            if (!item.Success) continue;

            var text = item.Groups[1].Value.Trim();
            var code = Code().Match(text);
            if (code.Success)
            {
                var name = Separators().Replace(text[..code.Index], string.Empty).Trim();
                candidates.Add((name, code.Groups[1].Value.Trim(), null, string.Empty));
            }
            else
            {
                candidates.Add((null, text, null, string.Empty));
            }
        }

        return candidates;
    }

    /// <summary>The rows of every table under <paramref name="headingName"/>, each
    /// cell keyed by its column's header in lower case, backticks dropped. A list
    /// or a paragraph in the section is not a row.</summary>
    private static List<Dictionary<string, string>> TableRows(string? markdown, string headingName)
    {
        var rows = new List<Dictionary<string, string>>();
        string[]? header = null;

        foreach (var raw in SectionLines(markdown, headingName))
        {
            var line = raw?.Trim();
            if (line is null || !line.StartsWith('|'))
            {
                header = null;
                continue;
            }

            var cells = Cells(line);
            if (header is null)
            {
                header = [.. cells.Select(cell => cell.ToLowerInvariant())];
                continue;
            }

            if (IsDelimiterRow(cells)) continue;

            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var column = 0; column < header.Length && column < cells.Length; column++)
            {
                row.TryAdd(header[column], Unquote(cells[column]));
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The lines of every section under <paramref name="headingName"/>,
    /// at any level, outside code fences: <see langword="null"/> where a section
    /// opens, then its lines as written.</summary>
    private static IEnumerable<string?> SectionLines(string? markdown, string headingName)
    {
        if (string.IsNullOrEmpty(markdown)) yield break;

        // A byte order mark is not text: File.ReadAllText drops it, Node keeps it.
        if (markdown[0] == '﻿') markdown = markdown[1..];

        var fence = (string?)null;
        int? sectionLevel = null;

        foreach (var raw in markdown.Split('\n').Select(line => line.TrimEnd('\r')))
        {
            var fenceMatch = FenceLine().Match(raw);
            if (fence is not null)
            {
                if (fenceMatch.Success && fenceMatch.Groups[1].Value[0] == fence[0] && fenceMatch.Groups[1].Length >= fence.Length) fence = null;
                continue;
            }

            if (fenceMatch.Success)
            {
                fence = fenceMatch.Groups[1].Value;
                continue;
            }

            var heading = Heading().Match(raw);
            if (heading.Success)
            {
                var level = heading.Groups[1].Length;
                if (sectionLevel is { } open && level <= open) sectionLevel = null;
                if (sectionLevel is null && string.Equals(heading.Groups[2].Value.Trim().TrimEnd('#').Trim(), headingName, StringComparison.OrdinalIgnoreCase))
                {
                    sectionLevel = level;
                    yield return null;
                }

                continue;
            }

            if (sectionLevel is not null) yield return raw;
        }
    }

    /// <summary>Whether <paramref name="folder"/> is the folder named after
    /// <paramref name="collection"/> — <c>people</c> for People, and
    /// <c>meeting-notes</c> for Meeting notes, its spaces read as hyphens.</summary>
    private static bool NamesCollection(string folder, BrainCollection collection) =>
        SameArea(folder, collection.Name) || SameArea(folder, collection.Name.Trim().Replace(' ', '-'));

    /// <summary><paramref name="path"/> with its first segment spelt as the area
    /// folder on disk that reads the same, when one does.</summary>
    private static string OnDisk(string path, IReadOnlyList<BrainArea> areas)
    {
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        var top = path[..slash];
        var area = areas.FirstOrDefault(candidate => string.Equals(candidate.Folder, top, StringComparison.OrdinalIgnoreCase))
                   ?? areas.FirstOrDefault(candidate => SameArea(candidate.Folder, top));
        return area is null ? path : area.Folder + path[slash..];
    }

    private static bool HasSection(string? markdown, string headingName) =>
        SectionLines(markdown, headingName).Any(line => line is null);

    private static bool IsDelimiterRow(string[] cells) =>
        cells.All(cell => cell.Length > 0 && cell.All(c => c is '-' or ':' or ' '));

    /// <summary>Whether <paramref name="folder"/> can be an area: one plain path
    /// segment, not a dot-folder, with no character a folder name cannot hold.</summary>
    public static bool IsAreaFolder(string? folder) =>
        !string.IsNullOrWhiteSpace(folder)
        && folder == folder.Trim()
        && !folder.StartsWith('.')
        && !folder.EndsWith('.')
        && folder.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0
        && !folder.Any(char.IsControl);

    /// <summary>An area's name from its folder: <c>_inbox</c> reads Inbox,
    /// <c>side-projects</c> reads Side projects.</summary>
    public static string NameFor(string folder)
    {
        var words = folder.Trim('_', '-', ' ').Replace('-', ' ').Replace('_', ' ');
        return words.Length == 0 ? folder : char.ToUpperInvariant(words[0]) + words[1..];
    }

    /// <summary>Whether two folders name one area: equal once the <c>_</c>,
    /// <c>-</c> and spaces at either end are dropped, ignoring case —
    /// <c>_archive</c>, <c>Archive</c> and <c>archive</c> are one area.
    /// <c>brain.mjs</c> compares the same way.</summary>
    public static bool SameArea(string left, string right) =>
        string.Equals(AreaKey(left), AreaKey(right), StringComparison.OrdinalIgnoreCase);

    private static string AreaKey(string folder) => folder.Trim('_', '-', ' ');

    /// <summary>Folder names in tab order: ordinal and case-insensitive, then
    /// ordinal, so two names that differ only in case still sort the same way
    /// every time. <c>brain.mjs</c> compares by upper case to match.</summary>
    private static readonly IComparer<string> FolderOrder = Comparer<string>.Create((left, right) =>
    {
        var order = StringComparer.OrdinalIgnoreCase.Compare(left, right);
        return order != 0 ? order : StringComparer.Ordinal.Compare(left, right);
    });

    /// <summary>Every entry of a listing: hidden and system ones and reparse
    /// points too — OneDrive's placeholders are reparse points — and none it may
    /// not read.</summary>
    private static readonly EnumerationOptions Listing = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0
    };

    /// <summary>A note by its name alone: <c>.md</c>, matched as case-sensitively
    /// as the builder's walk matches it.</summary>
    private static readonly EnumerationOptions NoteListing = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        MatchType = MatchType.Simple,
        MatchCasing = MatchCasing.CaseSensitive
    };

    /// <summary>The text of the Brain's <c>CONVENTIONS.md</c>, or null when it is
    /// missing or cannot be read.</summary>
    private static string? ReadConventions(string brainRoot)
    {
        try
        {
            var path = System.IO.Path.Combine(brainRoot, FileName);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The names of the folders at the Brain's root, links and
    /// placeholders included; none when it cannot be listed.</summary>
    private static List<string> TopFolders(string brainRoot)
    {
        try
        {
            return [.. new DirectoryInfo(brainRoot).EnumerateDirectories("*", Listing).Select(directory => directory.Name)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return [];
        }
    }

    /// <summary>
    /// How many notes sit under <paramref name="directory"/>: every <c>.md</c> file in
    /// it and its sub-folders, walked the way <see cref="HoldsNote"/> walks — dot
    /// sub-folders and linked folders left out, names only, so no file is opened and a
    /// cloud placeholder is never downloaded. Zero for a folder that does not exist or
    /// cannot be listed. What the Inbox counts as the Brain's notes still to file
    /// (<c>.devbook/domain/inbox/features.md#queue-health-bar</c>).
    /// </summary>
    public static int CountNotes(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        try
        {
            if (!Directory.Exists(directory)) return 0;

            var count = Directory.EnumerateFiles(directory, "*.md", NoteListing).Count();

            foreach (var child in new DirectoryInfo(directory).EnumerateDirectories("*", Listing))
            {
                if (child.Name.StartsWith('.')) continue;
                if (child.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsLink(child)) continue;
                count += CountNotes(child.FullName);
            }

            return count;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            // A folder that cannot be listed shows no note.
            return 0;
        }
    }

    /// <summary>
    /// Whether a <c>.md</c> file sits anywhere under <paramref name="directory"/>,
    /// outside its dot sub-folders: names only, stopping at the first, so no file
    /// is opened and a cloud placeholder is never downloaded. A sub-folder that is
    /// a link is not followed, as the builder's walk does not follow one; a
    /// placeholder folder is. A folder that holds no note is listed to the
    /// bottom, on every <see cref="Read"/> and so every staleness check: a large
    /// attachments tree costs its whole listing until it is ignored.
    /// </summary>
    private static bool HoldsNote(string directory)
    {
        try
        {
            if (Directory.EnumerateFiles(directory, "*.md", NoteListing).Any()) return true;

            foreach (var child in new DirectoryInfo(directory).EnumerateDirectories("*", Listing))
            {
                if (child.Name.StartsWith('.')) continue;
                if (child.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsLink(child)) continue;
                if (HoldsNote(child.FullName)) return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            // A folder that cannot be listed shows no note.
        }

        return false;
    }

    /// <summary>Whether a reparse-point folder is a link — a symbolic link or a
    /// junction, which could loop — rather than a placeholder. One whose target
    /// cannot be read is taken for a link, as <c>DevbookBuildFiles</c> takes it.</summary>
    private static bool IsLink(DirectoryInfo directory)
    {
        try
        {
            return directory.LinkTarget is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string[] Cells(string line)
    {
        var inner = line.Trim();
        if (inner.StartsWith('|')) inner = inner[1..];
        if (inner.EndsWith('|')) inner = inner[..^1];
        return [.. inner.Split('|').Select(cell => cell.Trim())];
    }

    private static string Unquote(string cell)
    {
        var match = Code().Match(cell);
        return (match.Success ? match.Groups[1].Value : cell).Trim();
    }

    // ASCII classes, spelt out, so the C# and JavaScript readers agree on every
    // character: .NET's \s and \d are not JavaScript's.
    [GeneratedRegex(@"^ {0,3}(`{3,}|~{3,})")]
    private static partial Regex FenceLine();

    [GeneratedRegex(@"^ {0,3}(#{1,6})[ \t]+(.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^[ \t]*(?:[-*+]|[0-9]+[.)])[ \t]+(.*)$")]
    private static partial Regex ListItem();

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex Code();

    [GeneratedRegex(@"[ \t]*[—–:-]+[ \t]*$")]
    private static partial Regex Separators();

    /// <summary>An <c>Order</c> cell: digits, few enough for both readers to hold
    /// exactly.</summary>
    [GeneratedRegex("^[0-9]{1,15}$")]
    private static partial Regex OrderNumber();

    /// <summary>The word <i>dated</i> in an area's <c>Holds</c> line.</summary>
    [GeneratedRegex(@"(?<![A-Za-z])dated(?![A-Za-z])", RegexOptions.IgnoreCase)]
    private static partial Regex DatedWord();
}

/// <summary>One area of the Brain: its name as the tab shows it, its top
/// folder, its place in the tab order, from 1, and a line on what goes there
/// (empty where the declaration gives none).</summary>
public sealed record BrainArea(string Name, string Folder, int Order, string Holds = "");

/// <summary>A lens folder (local ADR 0076 §2): a top folder <c>CONVENTIONS.md</c>
/// lists under <c>## Lens</c>, with the life every note in it takes unless its
/// own <c>life</c> field says otherwise. Never a tab.</summary>
public sealed record BrainLensFolder(string Folder, string Life)
{
    /// <summary>The life of a work note.</summary>
    public const string Work = "work";

    /// <summary>The life of a personal note.</summary>
    public const string Personal = "personal";
}

/// <summary>A collection (local ADR 0076 §3): a tab over every note whose
/// <c>type</c> is <paramref name="Type"/>, wherever it is filed, newest first
/// when <paramref name="Dated"/>.</summary>
public sealed record BrainCollection(string Name, string Type, bool Dated);

/// <summary>How a Brain lays out as tabs (<see cref="BrainConventions.Arrange"/>):
/// the area tabs, then — after a divider — the collection tabs, with the lens
/// folders behind them and the deeper ignored folders no tab lists.</summary>
public sealed record BrainLayout(
    IReadOnlyList<BrainAreaTab> Areas,
    IReadOnlyList<BrainCollectionTab> Collections,
    IReadOnlyList<BrainLensFolder> Lens,
    IReadOnlyList<string> IgnoredPaths);

/// <summary>One area tab: the area, the lens folders' sub-folders that merge
/// into it (<c>Work/projects</c> into Projects), and — on the Areas tab — one
/// group per lens folder for the rest of it.</summary>
public sealed record BrainAreaTab(BrainArea Area, IReadOnlyList<string> MergedFolders, IReadOnlyList<BrainLensGroup> LensGroups);

/// <summary>A lens folder's notes that merge into no area, listed under the
/// Areas tab as one group named <paramref name="Name"/>, without the
/// <paramref name="Excluded"/> sub-folders that merged elsewhere.</summary>
public sealed record BrainLensGroup(string Name, string Folder, IReadOnlyList<string> Excluded);

/// <summary>One collection tab, and the top folder named after it whose notes
/// it lists too (<c>journal</c> for Journal), or null when there is none.</summary>
public sealed record BrainCollectionTab(BrainCollection Collection, string? Folder);
