using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Devbook.Chapters;
namespace Backlog.Modules.Devbook.Adapters.Sqlite.Building;

/// <summary>
/// The <c>tests</c> entries the generator derives rather than reads: one
/// <c>e2e:playwright:&lt;spec&gt;#&lt;part&gt;</c>, or <c>e2e:dotnet:&lt;class&gt;</c>
/// for an xUnit journey class, per <c>#### Scenario:</c> case of a
/// <c>requirement</c> chapter whose <c>Proved by:</c> line names a part of a
/// journey that a spec in the repository implements, so nobody writes that
/// entry by hand.
///
/// <para>A port of the <c>Proved by:</c> half of <c>scenarioProblems</c>, with
/// <c>journeysOf</c>, <c>resolveFile</c> and <c>specIndex</c>, in the devbook
/// plugin's <c>scenario.mjs</c>, and of <c>provedByCases</c> and
/// <c>isScenariosFile</c> in its <c>metadata.mjs</c>. Only the derivation is
/// ported: the problems the same pass reports, and the register
/// <c>scenarios.json</c> is written from, reach no column the app writes
/// (local ADR 0015).</para>
///
/// <para>A journey is a <c>##</c> chapter typed <c>scenario</c> in a scenarios
/// file, addressed <c>&lt;path&gt;#&lt;slug&gt;</c>; its <c>###</c> headings are
/// its parts. A spec implements a journey by naming it in a
/// <c>// scenario: &lt;journey&gt;</c> line among its first ten, or a C# class by a
/// <c>[Journey("&lt;journey&gt;", "&lt;signature&gt;")]</c> attribute. The repository is
/// walked for specs only once a pointer resolves to a part, as there, so a
/// corpus with no journeys pays nothing.</para>
/// </summary>
internal static partial class DevbookScenarioTestEntries
{
    private const string DevbookPrefix = ".devbook/";
    private const string DomainPrefix = DevbookPrefix + "domain/";
    private const string ScenarioType = "scenario";
    private const int SpecHeaderLines = 10;

    private static readonly HashSet<string> SpecSkipDirectories =
        new(["node_modules", "bin", "obj", "dist", "build", "out", "coverage", "test-results", "playwright-report"], StringComparer.Ordinal);

    /// <summary>JavaScript's line terminators, which its <c>^</c> and <c>$</c>
    /// stop at under the <c>m</c> flag.</summary>
    private const string JsLineTerminators = "\\n\\r\\u2028\\u2029";

    /// <summary>JavaScript's <c>\s</c> and <c>\w</c>, and the <c>\b</c> before a
    /// word, which without the <c>u</c> flag know ASCII word characters alone.</summary>
    private const string S = "[" + DevbookMarkdown.JsWhitespaceClass + "]";
    private const string W = "[A-Za-z0-9_]";
    private const string WordStart = "(?<![A-Za-z0-9_])";

    [GeneratedRegex(@"\.(?:spec|test)\.[cm]?[jt]sx?\z")]
    private static partial Regex SpecFile();

    [GeneratedRegex(@"\.cs\z")]
    private static partial Regex CSharpFile();

    // `/[[,]\s*Journey(?:Attribute)?\s*\(\s*(?:address\s*:\s*)?"([^"]+)"\s*,\s*(?:signature\s*:\s*)?"([0-9a-fA-F]+)"\s*\)/g`.
    [GeneratedRegex(
        "[\\[,]" + S + "*Journey(?:Attribute)?" + S + "*\\(" + S + "*(?:address" + S + "*:" + S + "*)?\"([^\"]+)\"" + S + "*," + S
        + "*(?:signature" + S + "*:" + S + "*)?\"([0-9a-fA-F]+)\"" + S + "*\\)")]
    private static partial Regex CSharpJourney();

    // `/("(?:\\.|[^"\\\n])*")|\/\*[\s\S]*?\*\/|\/\/[^\n]*/g`: a string kept, a comment dropped.
    [GeneratedRegex("(\"(?:\\\\[^" + JsLineTerminators + "]|[^\"\\\\\\n])*\")|/\\*[\\s\\S]*?\\*/|//[^\\n]*")]
    private static partial Regex CSharpComment();

    // `/"(?:\\.|[^"\\\n])*"/g`, `.` stopping at a line terminator.
    [GeneratedRegex("\"(?:\\\\[^" + JsLineTerminators + "]|[^\"\\\\\\n])*\"")]
    private static partial Regex CSharpString();

    // `/\bnamespace\s+([A-Za-z_][\w.]*)\s*([;{])|\b(?:class|struct|interface|record(?:\s+(?:class|struct))?)\s+([A-Za-z_]\w*)|[{};]/g`.
    [GeneratedRegex(
        WordStart + "namespace" + S + "+([A-Za-z_][A-Za-z0-9_.]*)" + S + "*([;{])|" + WordStart + "(?:class|struct|interface|record(?:" + S
        + "+(?:class|struct))?)" + S + "+([A-Za-z_]" + W + "*)|[{};]")]
    private static partial Regex CSharpToken();

    // `/\[[^\]]*\]/g` and `/^[^\]]*\]/`: the attribute lists, and the rest of the one the match sat in.
    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex AttributeList();

    [GeneratedRegex(@"\A[^\]]*\]")]
    private static partial Regex AttributeListTail();

    // `/^[\s\w]*$/`: only modifiers between an attribute and the type it marks.
    [GeneratedRegex("\\A(?:" + S + "|" + W + ")*\\z")]
    private static partial Regex ModifiersOnly();

    // `/^\s*\/\/\s*scenario:\s*(\S+)\s*$/m`, with JavaScript's whitespace and
    // line boundaries.
    [GeneratedRegex(
        "(?:^|(?<=[" + JsLineTerminators + "]))[" + DevbookMarkdown.JsWhitespaceClass + "]*//[" + DevbookMarkdown.JsWhitespaceClass + "]*scenario:["
        + DevbookMarkdown.JsWhitespaceClass + "]*([^" + DevbookMarkdown.JsWhitespaceClass + "]+)[" + DevbookMarkdown.JsWhitespaceClass + "]*(?=[" + JsLineTerminators + "]|\\z)")]
    private static partial Regex SpecHeader();

    // `/^Scenario:/i`: JavaScript's case-insensitive match without the `u` flag
    // folds no non-ASCII letter onto these, so the classes are spelled out.
    [GeneratedRegex("^[Ss][Cc][Ee][Nn][Aa][Rr][Ii][Oo]:")]
    private static partial Regex ScenarioHeading();

    // `/^\s*Proved by:\s*(.*?)\s*$/`: `.` stops at a line terminator, and `$`
    // without the `m` flag is the end of the line alone.
    [GeneratedRegex(
        "^[" + DevbookMarkdown.JsWhitespaceClass + "]*Proved by:[" + DevbookMarkdown.JsWhitespaceClass + "]*([^" + JsLineTerminators + "]*?)["
        + DevbookMarkdown.JsWhitespaceClass + "]*\\z")]
    private static partial Regex ProvedByLine();

    /// <summary>
    /// The entries derived for each requirement, by its node id, each list in
    /// discovery order and without repeats. Empty when the corpus has no
    /// scenarios file, without reading anything.
    /// </summary>
    public static IReadOnlyDictionary<string, List<string>> Derive(
        string repositoryRoot,
        DevbookBuildLayout layout,
        IReadOnlyList<DevbookC4Graph.Document> documents)
    {
        var derived = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var files = new Dictionary<string, List<Journey>>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            if (IsScenariosFile(document.RelativePath)) files[document.RelativePath] = JourneysOf(document);
        }

        // No scenarios file, nothing a pointer could resolve to.
        if (files.Count == 0) return derived;

        IReadOnlyDictionary<string, Spec>? specs = null;
        foreach (var document in documents)
        {
            var folder = layout.ConventionFolderForPath(document.RelativePath);
            foreach (var (requirement, pointers) in ProvedByCases(document, folder))
            {
                foreach (var target in pointers)
                {
                    // A malformed pointer, an unresolved file or part: the
                    // checker reports each, and none derives an entry.
                    var hash = target.IndexOf('#', StringComparison.Ordinal);
                    if (hash <= 0) continue;

                    var filePart = target[..hash];
                    var part = target[(hash + 1)..];
                    if (!filePart.EndsWith(".md", StringComparison.Ordinal)) continue;

                    var resolved = filePart.StartsWith(DevbookPrefix, StringComparison.Ordinal)
                        ? filePart
                        : PosixJoin(PosixDirectoryName(document.RelativePath), filePart);
                    if (!files.TryGetValue(resolved, out var journeys)) continue;

                    var journey = journeys.Find(candidate => candidate.Parts.ContainsKey(part));
                    if (journey is null) continue;

                    specs ??= SpecIndex(repositoryRoot);
                    if (!specs.TryGetValue(journey.Id, out var spec)) continue;

                    var entry = DerivedEntry(spec, journey.Parts[part]);
                    if (!derived.TryGetValue(requirement, out var list)) derived[requirement] = list = [];
                    if (!list.Contains(entry, StringComparer.Ordinal)) list.Add(entry);
                }
            }
        }

        return derived;
    }

    /// <summary>
    /// <c>isScenariosFile</c>: <c>scenarios.md</c>, a split
    /// <c>scenarios.&lt;name&gt;.md</c>, or its subpage
    /// <c>scenarios.&lt;name&gt;.&lt;page&gt;.md</c>, directly in a bounded context
    /// folder of <c>.devbook/domain/</c>.
    /// </summary>
    private static bool IsScenariosFile(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        if (!normalized.StartsWith(DomainPrefix, StringComparison.Ordinal)) return false;

        var segments = normalized[DomainPrefix.Length..].Split('/');
        if (segments.Length != 2) return false;

        // domainFileName: an `.invariants` subpage has a page, and so is none.
        var name = segments[1].EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? segments[1][..^3] : segments[1];
        var parts = name.Split('.');
        var invariantsPage = parts.Length > 1 && parts[^1] == "invariants";

        return !invariantsPage && parts[0] == "scenarios" && segments[1].Split('.').Length <= 4;
    }

    /// <summary><c>journeysOf</c>: each <c>##</c> typed <c>scenario</c>, with the
    /// <c>###</c> parts under it by slug, the first heading of a slug kept.</summary>
    private static List<Journey> JourneysOf(DevbookC4Graph.Document document)
    {
        var journeys = new List<Journey>();
        Journey? journey = null;

        foreach (var chapter in document.Chapters)
        {
            if (chapter.Level == 2)
            {
                journey = chapter.Meta is not null && DevbookBuildLayout.ResolveType("domain", chapter.Meta) is ScenarioType
                    ? new Journey($"{document.RelativePath}#{chapter.Slug}")
                    : null;
                if (journey is not null) journeys.Add(journey);
                continue;
            }

            if (chapter.Level == 3 && journey is not null) journey.Parts.TryAdd(chapter.Slug, chapter.Text);
        }

        return journeys;
    }

    /// <summary>
    /// <c>provedByCases</c>, the pointers alone: for each <c>#### Scenario:</c> one
    /// level below a <c>requirement</c> chapter, the requirement's node id and the
    /// target of every <c>Proved by:</c> line in the case's body outside a fence —
    /// the generator's looser fence rule, as <see cref="DevbookMarkdown"/> reads
    /// headings by, not <see cref="DevbookChapterText.FenceMask"/>'s.
    /// </summary>
    private static IEnumerable<(string Requirement, List<string> Pointers)> ProvedByCases(DevbookC4Graph.Document document, string? folder)
    {
        var chapters = document.Chapters;
        string[]? lines = null;

        for (var index = 0; index < chapters.Count; index++)
        {
            var rule = chapters[index];
            if (rule.Meta is null || DevbookBuildLayout.ResolveType(folder, rule.Meta) is not "requirement") continue;

            lines ??= DevbookMarkdown.Lines(document.Markdown);
            for (var i = index + 1; i < chapters.Count && chapters[i].Level > rule.Level; i++)
            {
                var heading = chapters[i];
                if (heading.Level != rule.Level + 1 || !ScenarioHeading().IsMatch(heading.Text)) continue;

                var end = i + 1 < chapters.Count ? chapters[i + 1].Line : lines.Length + 1;
                var pointers = new List<string>();
                string? fence = null;

                for (var n = heading.Line; n < end - 1; n++)
                {
                    var marker = DevbookMarkdown.FenceMarker().Match(lines[n]);
                    if (fence is not null)
                    {
                        var closer = marker.Groups[1].Value;
                        if (marker.Success && closer[0] == fence[0] && closer.Length >= fence.Length) fence = null;
                        continue;
                    }

                    if (marker.Success)
                    {
                        fence = marker.Groups[1].Value;
                        continue;
                    }

                    var proved = ProvedByLine().Match(lines[n]);
                    if (proved.Success) pointers.Add(proved.Groups[1].Value);
                }

                yield return ($"{document.RelativePath}#{rule.Slug}", pointers);
            }
        }
    }

    /// <summary>
    /// <c>derivedEntry</c>: a Playwright spec runs one test per part, so its entry
    /// ends in the part's title; an xUnit journey class runs every part in one
    /// test, so its entry is the class's fully qualified name alone.
    /// </summary>
    internal static string DerivedEntry(Spec spec, string partTitle) =>
        spec.Runner == "dotnet" ? $"e2e:dotnet:{spec.Selector}" : $"e2e:playwright:{spec.Selector}#{partTitle}";

    /// <summary>
    /// <c>specJourneys</c>: the journeys one spec file names — a Playwright spec
    /// by its <c>// scenario:</c> header, with its path as the selector; a C# file
    /// by each <c>[Journey("&lt;address&gt;", "&lt;signature&gt;")]</c> that marks a
    /// type, with that type's fully qualified name. Comments are skipped in C#.
    /// </summary>
    internal static List<(string Address, Spec Spec)> SpecJourneys(string relativePath, string source)
    {
        if (!CSharpFile().IsMatch(relativePath))
        {
            var head = string.Join('\n', DevbookMarkdown.Lines(source).Take(SpecHeaderLines));
            var match = SpecHeader().Match(head);
            return match.Success ? [(NormalizeAddress(match.Groups[1].Value), new Spec("playwright", relativePath))] : [];
        }

        var code = CSharpComment().Replace(source, match => match.Groups[1].Success ? match.Groups[1].Value : string.Empty);
        var types = CSharpTypes(code);
        var found = new List<(string, Spec)>();
        foreach (Match match in CSharpJourney().Matches(code))
        {
            var end = match.Index + match.Length;
            var type = types.Find(candidate => candidate.Index >= end);
            if (type is null) continue;

            // Only attributes and modifiers may sit between the attribute and the
            // type it marks; anything else means it marks a member.
            var between = AttributeListTail().Replace(AttributeList().Replace(code[end..type.Index], string.Empty), string.Empty, 1);
            if (!ModifiersOnly().IsMatch(between)) continue;

            found.Add((NormalizeAddress(match.Groups[1].Value), new Spec("dotnet", type.Name)));
        }

        return found;
    }

    /// <summary>
    /// <c>csharpTypes</c>: every type a comment-free C# source declares, in source
    /// order, by where its declaration starts and its name fully qualified the
    /// way <c>dotnet test</c> names it — namespaces joined by <c>.</c>, a nested
    /// type joined to its outer one by <c>+</c>.
    /// </summary>
    private static List<DeclaredType> CSharpTypes(string code)
    {
        // String contents blanked, so a word inside a literal is never a keyword.
        var scan = CSharpString().Replace(code, match => $"\"{new string(' ', match.Length - 2)}\"");

        var scopes = new List<(string Kind, string? Name)>();
        string? fileNamespace = null;
        (string Kind, string? Name)? pending = null;
        var types = new List<DeclaredType>();

        string Qualified(string name)
        {
            var namespaces = new List<string>();
            if (!string.IsNullOrEmpty(fileNamespace)) namespaces.Add(fileNamespace);
            namespaces.AddRange(scopes.Where(scope => scope.Kind == "namespace" && !string.IsNullOrEmpty(scope.Name)).Select(scope => scope.Name!));
            var outer = scopes.Where(scope => scope.Kind == "type").Select(scope => scope.Name!).ToList();

            var parts = new List<string> { string.Join('.', [.. namespaces, outer.Count > 0 ? outer[0] : name]) };
            parts.AddRange(outer.Skip(1));
            if (outer.Count > 0) parts.Add(name);
            return string.Join('+', parts);
        }

        foreach (Match match in CSharpToken().Matches(scan))
        {
            if (match.Groups[1].Success)
            {
                if (match.Groups[2].Value == ";") fileNamespace = match.Groups[1].Value;
                else scopes.Add(("namespace", match.Groups[1].Value));
            }
            else if (match.Groups[3].Success)
            {
                pending = ("type", match.Groups[3].Value);
                types.Add(new DeclaredType(match.Index, Qualified(match.Groups[3].Value)));
            }
            else if (match.Value == "{")
            {
                scopes.Add(pending ?? ("block", null));
                pending = null;
            }
            else if (match.Value == "}")
            {
                if (scopes.Count > 0) scopes.RemoveAt(scopes.Count - 1);
            }
            else
            {
                pending = null;
            }
        }

        return types;
    }

    /// <summary><c>normalizeAddress</c>: forward slashes, no leading <c>./</c>.</summary>
    private static string NormalizeAddress(string address)
    {
        var normalized = address.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized[2..];
        return normalized;
    }

    /// <summary>
    /// <c>specIndex</c>: every spec in the repository that names the journey it
    /// implements, by the journey's id; where two name one, the first in path
    /// order. Dot-folders and build output are not walked, nor is any link, as
    /// Node's <c>Dirent</c> sees none as a file or a folder.
    /// </summary>
    private static Dictionary<string, Spec> SpecIndex(string repositoryRoot)
    {
        var found = new List<string>();
        var pending = new Stack<string>();
        pending.Push(string.Empty);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            foreach (var (name, isDirectory) in DevbookBuildFiles.Entries(repositoryRoot, current))
            {
                var child = current.Length == 0 ? name : $"{current}/{name}";
                if (isDirectory)
                {
                    if (!name.StartsWith('.') && !SpecSkipDirectories.Contains(name)) pending.Push(child);
                }
                else if (SpecFile().IsMatch(name) || CSharpFile().IsMatch(name))
                {
                    found.Add(child);
                }
            }
        }

        // JavaScript's default sort: by UTF-16 code unit.
        found.Sort(StringComparer.Ordinal);

        var index = new Dictionary<string, Spec>(StringComparer.Ordinal);
        foreach (var path in found)
        {
            string text;
            try
            {
                text = DevbookBuildFiles.ReadText(repositoryRoot, path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var (address, spec) in SpecJourneys(path, text)) index.TryAdd(address, spec);
        }

        return index;
    }

    /// <summary><c>path.posix.dirname</c> of a document's repository path, which
    /// has no trailing slash.</summary>
    private static string PosixDirectoryName(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash switch
        {
            < 0 => ".",
            0 => "/",
            _ => path[..slash]
        };
    }

    /// <summary><c>path.posix.join</c> of a folder and a file name ending
    /// <c>.md</c>: joined with a slash, then normalized — empty and <c>.</c>
    /// segments dropped, <c>..</c> taking the one before it, or kept above a
    /// relative root.</summary>
    private static string PosixJoin(string directory, string file)
    {
        var joined = $"{directory}/{file}";
        var absolute = joined.StartsWith('/');

        var kept = new List<string>();
        foreach (var segment in joined.Split('/'))
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (kept.Count > 0 && kept[^1] != "..") kept.RemoveAt(kept.Count - 1);
                else if (!absolute) kept.Add("..");
                continue;
            }

            kept.Add(segment);
        }

        var normalized = new StringBuilder(absolute ? "/" : string.Empty).AppendJoin('/', kept);
        if (normalized.Length == 0) normalized.Append('.');
        return normalized.ToString();
    }

    /// <summary>The spec that implements a journey: the runner it runs on and what
    /// selects it there — a Playwright spec's path, an xUnit class's name.</summary>
    internal sealed record Spec(string Runner, string Selector);

    /// <summary>A type declaration: where it starts and its qualified name.</summary>
    private sealed record DeclaredType(int Index, string Name);

    /// <summary>One journey: its <c>&lt;path&gt;#&lt;slug&gt;</c> id and its parts,
    /// heading text by slug.</summary>
    private sealed class Journey(string id)
    {
        public string Id { get; } = id;

        public Dictionary<string, string> Parts { get; } = new(StringComparer.Ordinal);
    }
}
