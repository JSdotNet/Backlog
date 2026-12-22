using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Brain is its own bounded context, and Devbook knows nothing of it (local ADR
/// 0092 §8).
///
/// <para>
/// The Brain conforms to Devbook: it reads, indexes and renders its notes with
/// Devbook's machinery, and shows them on the Devbook pane through the pane's mode
/// extension point. The edge runs one way. Devbook's three projects name no Brain
/// type, no Brain namespace and none of the Brain's own words, the PARA areas, the
/// Ignore list and Capture, and reference no Brain project. A Brain concept that
/// creeps back into Devbook fails here with the file and line, rather than waiting
/// for someone to notice the context map no longer holds.
/// </para>
/// <para>
/// The forbidden type names are read from the Brain projects themselves, so a Brain
/// type added later is forbidden in Devbook without touching this file.
/// <see cref="The_brain_type_list_is_read_from_the_brain_projects"/> keeps that read
/// from coming back empty and passing for the wrong reason.
/// </para>
/// </summary>
public sealed partial class BrainModuleBoundaryTests
{
    private const string BrainModules = "src/Modules/Brain";
    private const string BrainModule = "src/Modules/Brain/Backlog.Modules.Brain";
    private const string DevbookAbstractions = "src/Modules/Devbook/Backlog.Modules.Devbook.Abstractions";
    private const string DevbookUi = "src/Modules/Devbook/Backlog.Modules.Devbook.UI";
    private const string DevbookContractsUi = "src/Modules/Devbook/Backlog.Modules.Devbook.Contracts.UI";
    private const string DevbookModule = "src/Modules/Devbook/Backlog.Modules.Devbook";
    private const string DevbookAdapter = "src/Modules/Devbook/Backlog.Modules.Devbook.Adapters";

    private static readonly string[] DevbookProjects = [DevbookAbstractions, DevbookModule, DevbookUi, DevbookContractsUi, DevbookAdapter];

    /// <summary>
    /// Where "capture" means a screenshot a scenario run took, not the Brain's
    /// Capture. Only the plain word is let through here; a code name such as
    /// <c>CanCapture</c> or <c>OnCaptured</c> is still reported in these files.
    /// A path ending in <c>/</c> covers the folder.
    /// </summary>
    private static readonly (string Path, string Reason)[] ScreenshotCapture =
    [
        ($"{DevbookUi}/DevbookScenarioShot.razor", "a scenario screenshot the run captured"),
        ($"{DevbookUi}/DevbookScenarioStore.cs", "a scenario screenshot the run captured"),
        ($"{DevbookAdapter}/FileSystem/Scenarios/", "a scenario screenshot the run captured"),
    ];

    /// <summary>
    /// Devbook members that keep a name saying Brain, accepted under scope decision
    /// Q1 of the change behind local ADR 0092 §8: each carries no Brain type and none of the Brain's
    /// words, and shell code or tests address it by that name. They are listed so the
    /// acceptance is explicit — <see cref="Accepted_residue_names_no_brain_concept"/>
    /// proves each still matches no forbidden pattern, so none of them is an exemption.
    /// </summary>
    public static TheoryData<string, string> AcceptedResidue() => new()
    {
        { "ShowsBrainChanged", $"{DevbookUi}/DevbookPane.razor" },
        { "BrainMode", $"{DevbookUi}/DevbookPane.razor" },
        { "OnOpenRepositoryChapter", $"{DevbookUi}/DevbookPane.razor" },
        { "BrainOffered", $"{DevbookContractsUi}/DevbookScope.cs" },
        { "IsBrain", $"{DevbookContractsUi}/DevbookAtlas.cs" },
        { "IsBrain", $"{DevbookUi}/DevbookSearchMerge.cs" },
        { "ForBrainNote", $"{DevbookContractsUi}/DevbookChapterLink.cs" },
        { "LoadBrainAsync", $"{DevbookUi}/DevbookMenu.cs" },
        { "devbook-stack--brain", $"{DevbookUi}/DevbookPane.razor" },
        { "devbook-stack__brain-", $"{DevbookUi}/DevbookPane.razor" },
    };

    [Fact]
    public void Devbook_names_no_brain_concept()
    {
        var patterns = ForbiddenPatterns();

        var offenders = DevbookProjects
            .SelectMany(project => SourceFiles(project, ".cs", ".razor"))
            .SelectMany(file => Offences(file, patterns))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Devbook names a Brain concept. The Brain conforms to Devbook, never the other way "
            + "(local ADR 0092 §8); move the code to the Brain projects, or reword the comment:\n"
            + string.Join('\n', offenders));
    }

    [Fact]
    public void Devbook_references_no_brain_project()
    {
        var offenders = DevbookProjects
            .Select(project => ProjectFile(project))
            .SelectMany(csproj => XDocument.Load(csproj.FullName)
                .Descendants()
                .Where(element => element.Name.LocalName is "ProjectReference" or "InternalsVisibleTo")
                .Select(element => (string?)element.Attribute("Include") ?? "")
                .Where(NamesABrainProject)
                .Select(include => $"{Repository.RelativePath(csproj)}: {include}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Devbook project references a Brain project or opens its internals to one "
            + "(local ADR 0092 §8):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Devbook_holds_no_brain_file()
    {
        var offenders = new[] { "src/Modules/Devbook" }
            .Select(Folder)
            .Where(folder => folder.Exists)
            .SelectMany(folder => folder.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            .Where(item => !IsBuildOutput(item))
            .Where(item => item is FileInfo
                ? item.Name.StartsWith("Brain", StringComparison.Ordinal)
                : item.Name.Equals("Brain", StringComparison.Ordinal))
            .Select(Repository.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Brain file or folder is back under Devbook; it belongs in src/Modules/Brain "
            + "(local ADR 0092 §8):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void The_brain_type_list_is_read_from_the_brain_projects()
    {
        var types = BrainTypeNames();

        Assert.NotEmpty(types);

        foreach (var expected in new[]
        {
            "BrainConventions", "BrainArea", "IBrainNoteWriter", "BrainNoteDraft", "BrainCorpusProfile", "BrainDevbookPanel",
        })
        {
            Assert.Contains(expected, types);
        }
    }

    [Theory]
    [MemberData(nameof(AcceptedResidue))]
    public void Accepted_residue_names_no_brain_concept(string name, string path)
    {
        var file = new FileInfo(Path.Combine([Repository.Root.FullName, .. path.Split('/')]));

        Assert.True(file.Exists, $"{path} is gone; drop {name} from AcceptedResidue.");
        Assert.True(
            File.ReadAllText(file.FullName).Contains(name, StringComparison.Ordinal),
            $"{name} is no longer in {path}; drop it from AcceptedResidue.");

        var matches = ForbiddenPatterns()
            .Where(pattern => pattern.Regex.IsMatch(name))
            .Select(pattern => pattern.Regex.ToString())
            .ToList();

        Assert.True(
            matches.Count == 0,
            $"{name} is accepted residue, yet it matches a forbidden pattern: rename it instead:\n"
            + string.Join('\n', matches));
    }

    /// <summary>
    /// The Brain's rules, its use cases and, folded in, its adapters sit in its module (local
    /// ADR 0085 §5, §8 and §10): the module reaches other contexts through their contract
    /// projects, technology through Infrastructure and Devbook's published database read surface,
    /// and no screen.
    /// </summary>
    [Fact]
    public void The_brain_module_holds_the_rules_and_its_adapters_and_sees_no_screen()
    {
        var module = References(ProjectFile(BrainModule));

        Assert.Contains("Backlog.Modules.Brain.Contracts", module);

        var beyond = module
            .Where(name => name != "Backlog.SharedKernel"
                && !Repository.IsContractProject(name)
                && !name.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)
                && name != "Backlog.Modules.Devbook.Contracts.Database")
            .ToList();

        Assert.True(
            beyond.Count == 0,
            "Backlog.Modules.Brain references only the shared kernel, contract projects, Infrastructure and Devbook's "
            + "published database read surface (local ADR 0085 §5, §8):\n"
            + string.Join('\n', beyond));

        foreach (var file in new[] { "BrainPickup.cs", "InboxBrainTarget.cs" })
        {
            Assert.True(
                File.Exists(Path.Combine(Folder(BrainModule).FullName, file)),
                $"{file} is the Brain's rule and belongs in {BrainModule} (local ADR 0085 §10).");
        }
    }

    [Fact]
    public void The_brains_storage_reaches_devbook_through_its_published_surface()
    {
        var module = References(ProjectFile(BrainModule));

        Assert.Contains("Backlog.Modules.Devbook.Abstractions", module);
        Assert.DoesNotContain(module, name => name.EndsWith(".UI", StringComparison.Ordinal));
        Assert.DoesNotContain("Backlog.Modules.Devbook", module);
        Assert.DoesNotContain("Backlog.Modules.Devbook.Adapters", module);

        // The corpus profile is Devbook's published hook: the Brain's profile derives
        // from it through .Abstractions, never through Devbook's adapters.
        var profile = File.ReadAllText(Path.Combine(Folder(BrainModule).FullName, "Storage", "BrainCorpusProfile.cs"));

        Assert.Contains("using Backlog.Modules.Devbook.Abstractions;", profile, StringComparison.Ordinal);
        Assert.DoesNotContain("Backlog.Modules.Devbook.Adapters", profile, StringComparison.Ordinal);
        Assert.True(
            File.Exists(Path.Combine(Folder(DevbookAbstractions).FullName, "DevbookCorpusProfile.cs")),
            "DevbookCorpusProfile is the hook Devbook publishes for another corpus; it belongs in "
            + DevbookAbstractions + ".");
    }

    [Fact]
    public void Nothing_beside_the_brain_references_a_brain_project_and_the_hosts_compose_its_adapters()
    {
        Assert.False(
            Folder("src/Infrastructure/Backlog.Infrastructure.Brain").Exists
            && Folder("src/Infrastructure/Backlog.Infrastructure.Brain").EnumerateFiles("*.csproj").Any(),
            "Backlog.Infrastructure.Brain is back; the Brain's adapters are folded into Backlog.Modules.Brain "
            + "(local ADR 0085 §8).");

        foreach (var project in new[] { "src/Infrastructure/Backlog.Infrastructure.FileSystem", DevbookModule, DevbookAdapter })
        {
            var references = References(ProjectFile(project));

            Assert.True(
                !references.Any(NamesABrainProject),
                $"{project} references a Brain project; Backlog.Modules.Brain plugs the Brain in:\n"
                + string.Join('\n', references.Where(NamesABrainProject)));
        }

        var composition = References(ProjectFile("src/App/Backlog.Desktop.Composition"));

        Assert.Contains("Backlog.Modules.Brain.UI", composition);
        Assert.Contains("Backlog.Modules.Brain", composition);

        foreach (var head in new[] { "src/App/Backlog.Desktop", "src/Harness/Backlog.Desktop.WebHarness" })
        {
            Assert.Contains("Backlog.Desktop.Composition", References(ProjectFile(head)));
        }

        var brainProjects = new[]
        {
            "src/Modules/Brain/Backlog.Modules.Brain/Backlog.Modules.Brain.csproj",
            "src/Modules/Brain/Backlog.Modules.Brain.Contracts/Backlog.Modules.Brain.Contracts.csproj",
            "src/Modules/Brain/Backlog.Modules.Brain.UI/Backlog.Modules.Brain.UI.csproj",
            "tests/Backlog.Modules.Brain.UnitTests/Backlog.Modules.Brain.UnitTests.csproj",
        };

        var solution = Repository.SolutionProjects().Replace('\\', '/');
        var filter = SolutionFilterProjects();

        foreach (var project in brainProjects)
        {
            Assert.True(solution.Contains($"\"{project}\"", StringComparison.Ordinal), $"{project} is not in Backlog.slnx.");
            Assert.True(filter.Contains(project), $"{project} is not in Backlog.WithoutAppHeads.slnf.");
        }
    }

    /// <summary>
    /// The Brain's screens send its use cases (local ADR 0085 §6): a write the pane makes goes through
    /// its handler and the pipeline, never straight to the store the handler writes through, which the
    /// Contracts still publish for the handlers and the presence checks.
    /// </summary>
    [Fact]
    public void The_brain_screens_send_the_use_cases_rather_than_write_the_stores()
    {
        var offenders = SourceFiles($"{BrainModules}/Backlog.Modules.Brain.UI", ".cs", ".razor")
            .SelectMany(file => file.Text.Split('\n')
                .Select((line, index) => (line, index))
                .Where(row => StoreWrite().IsMatch(row.line))
                .Select(row => $"{file.RelativePath}:{row.index + 1}: {row.line.Trim()}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Brain screen writes a store directly; send the write's use case through its ICommandHandler instead:\n"
            + string.Join('\n', offenders));
    }

    [Fact]
    public void AddBrainModule_is_defined_once_in_the_brain_ui_extensions_folder()
    {
        var definitions = new[] { "src" }
            .SelectMany(root => SourceFiles(root, ".cs"))
            .Where(file => ModuleDefinition().IsMatch(file.Text))
            .ToList();

        var definition = Assert.Single(definitions);

        Assert.Equal($"{BrainModules}/Backlog.Modules.Brain.UI/Extensions/BrainModuleRegistration.cs", definition.RelativePath);
    }

    /// <summary>
    /// Every type declared in the Brain projects: the <c>class</c>, <c>record</c>,
    /// <c>interface</c>, <c>enum</c> and <c>struct</c> names in their C# files, and each
    /// Razor component by its file name. Comment lines are skipped and a type name
    /// starts with a capital, so prose such as "a class that" adds no "that".
    /// </summary>
    private static HashSet<string> BrainTypeNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var root in new[] { BrainModules })
        {
            foreach (var file in SourceFiles(root, ".cs"))
            {
                var code = string.Join('\n', file.Text.Split('\n').Where(line => !CommentLine().IsMatch(line)));

                foreach (Match match in TypeDeclaration().Matches(code))
                {
                    // A use case's nested Command, Query, Response, Handler and Tool are the shape every
                    // module's use cases share (local ADR 0085 §6), not a Brain word.
                    if (UseCaseMembers.Contains(match.Groups[1].Value)) continue;

                    names.Add(match.Groups[1].Value);
                }
            }

            foreach (var file in SourceFiles(root, ".razor"))
            {
                var stem = Path.GetFileNameWithoutExtension(file.RelativePath);

                if (!stem.StartsWith('_')) names.Add(stem);
            }
        }

        return names;
    }

    private static readonly HashSet<string> UseCaseMembers = new(StringComparer.Ordinal) { "Command", "Query", "Response", "Handler", "Tool" };

    private static List<ForbiddenPattern> ForbiddenPatterns()
    {
        var patterns = BrainTypeNames()
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => new ForbiddenPattern(new Regex($@"\b{Regex.Escape(name)}\b"), ScreenshotExempt: false))
            .ToList();

        patterns.AddRange(
        [
            // The Brain's namespaces, and the old infrastructure project's name.
            new(new Regex(@"Backlog\.Modules\.Brain"), false),
            new(new Regex(@"Backlog\.Infrastructure\.Brain"), false),

            // The PARA areas: the acronym, the stored attribute, and a lowercase para
            // outside the <para> doc tags.
            new(new Regex(@"\bPARA\b"), false),
            new(new Regex("\"para\""), false),
            new(new Regex(@"(?<![</])\bpara\b(?!>)"), false),

            // The Ignore list.
            new(new Regex(@"\bIgnoreHeading\b"), false),
            new(new Regex(@"\bReadIgnored\b"), false),
            new(new Regex(@"\bignore list\b", RegexOptions.IgnoreCase), false),

            // A Brain area's key names.
            new(new Regex(@"\bBrainArea\w*"), false),

            // Capture: the word, except where it means a scenario screenshot, and the
            // code names everywhere.
            new(new Regex(@"\bcapture\b", RegexOptions.IgnoreCase), true),
            new(new Regex(@"\b(?:Can|On|Brain)Captur\w*"), false),
        ]);

        return patterns;
    }

    private static IEnumerable<string> Offences(SourceFile file, List<ForbiddenPattern> patterns)
    {
        var screenshot = ScreenshotCapture.Any(exempt => exempt.Path.EndsWith('/')
            ? file.RelativePath.StartsWith(exempt.Path, StringComparison.Ordinal)
            : file.RelativePath.Equals(exempt.Path, StringComparison.Ordinal));

        var lines = file.Text.Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            foreach (var pattern in patterns)
            {
                if (screenshot && pattern.ScreenshotExempt) continue;

                var match = pattern.Regex.Match(lines[index]);

                if (match.Success) yield return $"{file.RelativePath}:{index + 1}: {match.Value}";
            }
        }
    }

    private static bool NamesABrainProject(string include) =>
        include.Contains("Backlog.Modules.Brain", StringComparison.Ordinal);

    private static List<string> References(FileInfo csproj) => Repository.ReferencedProjectNames(csproj).ToList();

    private static FileInfo ProjectFile(string project)
    {
        var folder = Folder(project);
        var csproj = new FileInfo(Path.Combine(folder.FullName, folder.Name + ".csproj"));

        Assert.True(csproj.Exists, $"{project} has no {folder.Name}.csproj.");

        return csproj;
    }

    private static HashSet<string> SolutionFilterProjects()
    {
        using var filter = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(Repository.Root.FullName, "Backlog.WithoutAppHeads.slnf")));

        return filter.RootElement.GetProperty("solution").GetProperty("projects")
            .EnumerateArray()
            .Select(project => project.GetString()!.Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static DirectoryInfo Folder(string relative) =>
        new(Path.Combine([Repository.Root.FullName, .. relative.Split('/')]));

    private static bool IsBuildOutput(FileSystemInfo item)
    {
        var path = Path.GetRelativePath(Repository.Root.FullName, item.FullName).Replace('\\', '/');

        return path.Split('/').Any(segment => segment is "bin" or "obj");
    }

    private static IEnumerable<SourceFile> SourceFiles(string root, params string[] extensions) =>
        Repository.SourceFilesUnder(Folder(root), extensions)
            .OrderBy(file => file.FullName, StringComparer.Ordinal)
            .Select(file => new SourceFile(Repository.RelativePath(file), File.ReadAllText(file.FullName)));

    private sealed record SourceFile(string RelativePath, string Text);

    /// <param name="ScreenshotExempt">Skipped in <see cref="ScreenshotCapture"/>'s files.</param>
    private sealed record ForbiddenPattern(Regex Regex, bool ScreenshotExempt);

    [GeneratedRegex(@"(?:class|record|interface|enum|struct)\s+([A-Z]\w*)")]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"^\s*(?://|\*|/\*)")]
    private static partial Regex CommentLine();

    [GeneratedRegex(@"\.(?:SetRatingAsync|MarkReadAsync|SetNoteAsync|FileAsync|JournalAsync|ProcessAsync|RepointTasksAsync|CreateTasksAsync|CreateTaskAsync|CreateConventionsAsync|AppendAsync|AppendTaskAsync|ArchiveAsync|SendTasksToInboxAsync|WriteAsync|AddAsync)\(")]
    private static partial Regex StoreWrite();

    [GeneratedRegex(@"public\s+static\s+IServiceCollection\s+AddBrainModule\s*\(")]
    private static partial Regex ModuleDefinition();
}
