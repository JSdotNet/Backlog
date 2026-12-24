using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The repository layout these tests read, rooted at the folder that holds
/// <c>src</c>, <c>tests</c>, and <c>Backlog.slnx</c>, so they keep working no
/// matter where the build output lands.
/// </summary>
internal static class Repository
{
    /// <inheritdoc cref="RepositoryRoot.Root" />
    public static DirectoryInfo Root { get; } = RepositoryRoot.Root;

    public static IEnumerable<FileInfo> ProjectsUnder(params string[] segments)
    {
        var folder = new DirectoryInfo(Path.Combine([Root.FullName, .. segments]));
        return folder.Exists
            ? folder.EnumerateFiles("*.csproj", SearchOption.AllDirectories)
                .Where(f => !f.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            : [];
    }

    /// <summary>
    /// Every project that renders screens: the <c>.UI</c> projects under
    /// <c>src/App</c> and the per-context <c>.UI</c> projects under
    /// <c>src/Modules</c>.
    ///
    /// <para>The desktop's three contexts used to be folders inside
    /// <c>Backlog.Desktop.UI</c>, so a rule scoped to <c>src/App</c> covered
    /// them by accident. They are their own projects under <c>src/Modules</c>
    /// now, and a rule that still reads only <c>src/App</c> keeps passing while
    /// seeing nothing but the shell's chrome and the mobile app — green for the
    /// wrong reason, which is worse than red. Anything that is about screens
    /// asks for this instead of naming a folder.</para>
    /// </summary>
    public static IEnumerable<FileInfo> UserInterfaceProjects() =>
        ProjectsUnder("src", "App")
            .Concat(ProjectsUnder("src", "Modules"))
            .Where(IsUserInterface);

    /// <summary>
    /// The folders the application's own UI lives in: all of <c>src/App</c> —
    /// which holds the executable heads' <c>wwwroot</c> as well as the UI
    /// projects — plus each module's <c>.UI</c> project folder. The counterpart
    /// to <see cref="UserInterfaceProjects"/> for rules that read files rather
    /// than project references.
    /// </summary>
    public static IEnumerable<DirectoryInfo> UserInterfaceFolders()
    {
        var app = new DirectoryInfo(Path.Combine(Root.FullName, "src", "App"));
        if (app.Exists) yield return app;

        foreach (var project in ProjectsUnder("src", "Modules").Where(IsUserInterface))
        {
            yield return project.Directory!;
        }
    }

    /// <summary>
    /// Every project <c>Backlog.slnx</c> lists, one quoted path per line in the
    /// backslash form <c>Backlog.WithoutAppHeads.slnf</c> writes:
    /// <c>"src\App\Backlog.Desktop\Backlog.Desktop.csproj"</c>. The rules that
    /// check a project is in the solution read this rather than the XML, so a
    /// layout change to the solution file is one change here.
    /// </summary>
    public static string SolutionProjects() =>
        string.Join(
            '\n',
            XDocument.Load(Path.Combine(Root.FullName, "Backlog.slnx"))
                .Descendants("Project")
                .Select(project => $"\"{((string)project.Attribute("Path")!).Replace('/', '\\')}\""));

    /// <summary>
    /// The modules whose <c>.Adapters</c> project has folded into the module (local ADR 0085 §8),
    /// each with the folders of its implementation project that hold its adapters: storage, MCP
    /// tools, the sync port's answer and the joins over a technology or another context. For these
    /// modules folder rules replace the project rules: the module may reference technology, and
    /// nothing under a <c>Domain/</c> folder uses it (<c>ModuleBoundaryTests</c>); a change signal
    /// is raised outside these folders (<see cref="ChangeSignalRaiserTests"/>).
    ///
    /// <para>A fold step adds its module here, with its adapter folders, in the same change that
    /// deletes the module's <c>.Adapters</c> project. Sync never folds (local ADR 0085 §11), and the
    /// modules not listed keep the project rules.</para>
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> FoldedModules { get; } =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Work"] = ["Storage", "Mcp", "Sync", "FileSystem", "GitHub", "SpecManager"],
            ["Inbox"] = ["Storage", "Mcp", "Sync", "FileSystem"],
            ["Repositories"] = ["GitHub", "FileSystem", "Sync", "Mcp"],
            ["Capture"] = ["Feeds", "YouTube", "Website", "EventPages", "Import", "Events", "Inbox", "FileSystem"],
            ["Calendar"] = ["FileSystem"],
            ["Events"] = ["Storage", "Mcp", "Sync", "FileSystem", "AzureMaps"],
            ["Notifications"] = ["Storage", "Mcp", "Sync", "FileSystem"],
            ["Sessions"] = ["Storage", "Mcp", "Sync", "FileSystem", "GitHub", "Transcripts", "DeliveryRuns", "Subjects"],
            ["Brain"] = ["Storage", "Mcp", "FileSystem"],
            ["Devbook"] = ["Storage", "Mcp", "FileSystem", "Roslyn", "Sync"],
            ["DevPc"] = ["Cli", "FileSystem"],
            ["Insights"] = ["GitHub", "Claude", "FileSystem"],
            ["Factory"] = ["FileSystem", "Git", "GitHub", "Sync", "Sessions", "Work", "Gates", "Repositories", "Notifications", "Mcp"],
        };

    /// <summary>
    /// The folded modules that keep no <c>Domain/</c> folder, each with its written reason (local ADR
    /// 0085 §13): they hold no aggregate, so the domain folder rule has nothing to scan in them. The
    /// rule still holds that such a module has no <c>Domain/</c> folder, so a domain that arrives is
    /// scanned.
    /// </summary>
    public static IReadOnlyDictionary<string, string> FoldedModulesWithoutADomain { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Repositories"] = "GitHub holds a pull request; its rules — the verdict, the stack, the merge offer — are pure functions published in Repositories.Contracts (local ADR 0085 §7, ADR 0102), and the environments' rules sit in Services/.",
            ["Capture"] = "A run's rules are its handler's, over ports; Capture keeps no aggregate, and its vocabulary is published in Capture.Contracts.",
            ["Calendar"] = "The Calendar owns no data (local ADR 0099 §3): it draws layers its sources answer, and keeps only its view choices, which the host stores.",
            ["Sessions"] = "Sessions records what agents did — session files read off the disk, delivery runs, queued requests, waiting questions — and its rules are pure functions over those records or its relay over ports; it keeps no aggregate whose invariants a domain folder would hold.",
            ["Brain"] = "A Brain note is a file the person owns, edited outside the app as much as in it: the Brain's rules are pure functions over a note's text and the folder's conventions, published in Brain.Contracts, and it keeps no aggregate whose invariants a domain folder would hold.",
            ["Devbook"] = "A devbook is a folder of chapters the repository owns, and devbook.db a build output rebuilt from it: the chapter format and its rules are pure functions in Chapters/, Quality/ and Remarks/, and the two records Backlog keeps of its own — the remark and the subject state — are published with their rules in Devbook.Contracts, since the Brain, Sessions, Work and the sync exchange read and write them; no aggregate is left for a domain folder to hold.",
            ["DevPc"] = "A tool is a row of the catalog file a person edits by hand, overlaid by one PC's own config: Dev PC Management's rules are pure functions over that catalog and the CLIs' answers — the command lines, the refresh order, an Update all and its last-run record — and it keeps no aggregate whose invariants a domain folder would hold.",
            ["Insights"] = "Insights derives and owns nothing: every figure is computed from what another context or a provider already holds - sessions, tasks, plans, spend, drift - by the pure derivations in Services/, so it keeps no aggregate whose invariants a domain folder would hold.",
            ["Factory"] = "The Factory's rules sit in the folders named for them - Checking/ over the factory contract, Autonomy/ for the record and its policy, Sequencing/ for the lane walk and its gates, Shipping/ for the ship flow and the merge queue - as pure functions and records over ports; the configuration itself is a committed file the repository owns, so no aggregate's invariants need a domain folder.",
        };

    /// <summary>The implementation project of a module in <see cref="FoldedModules"/>:
    /// <c>Backlog.Modules.&lt;Module&gt;</c> itself, not its contracts or screens.</summary>
    public static bool IsFoldedModule(FileInfo project) =>
        FoldedModules.Keys.Any(module =>
            Path.GetFileNameWithoutExtension(project.Name).Equals("Backlog.Modules." + module, StringComparison.Ordinal));

    /// <summary>The source files in the adapter folders of a folded module's implementation
    /// project: every <c>.cs</c> under a folder <see cref="FoldedModules"/> names, at any depth,
    /// so <c>Tasks/Storage/</c> and the module-wide <c>Storage/</c> both count — and every use-case
    /// file that holds an MCP tool, which sits in its area beside the handler it calls rather than
    /// in an <c>Mcp/</c> folder (local ADR 0085 §6).</summary>
    public static IEnumerable<FileInfo> FoldedAdapterSourceFiles() =>
        FoldedModules.SelectMany(module =>
        {
            var project = new DirectoryInfo(Path.Combine(Root.FullName, "src", "Modules", module.Key, "Backlog.Modules." + module.Key));
            return SourceFilesUnder(project, ".cs").Where(file =>
            {
                var folders = Path.GetRelativePath(project.FullName, file.DirectoryName!)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return folders.Any(folder => module.Value.Contains(folder, StringComparer.Ordinal))
                    || HoldsAnMcpTool(file);
            });
        });

    /// <summary>Whether <paramref name="file"/> declares an MCP tool class.</summary>
    public static bool HoldsAnMcpTool(FileInfo file) =>
        File.ReadLines(file.FullName).Any(line => line.TrimStart().StartsWith("[McpServerToolType]", StringComparison.Ordinal));

    /// <summary>
    /// The modules whose contract project is <c>Backlog.Modules.&lt;Module&gt;.Contracts</c>
    /// (local ADR 0085 §7). Every other module still publishes
    /// <c>Backlog.Modules.&lt;Module&gt;.Abstractions</c>.
    ///
    /// <para>A module's rename step adds it here in the same change that renames its
    /// <c>.Abstractions</c> project, folder and namespace to <c>.Contracts</c>, as plan entry
    /// <c>pilot-work-contracts</c> did for Work. When every module is listed, the
    /// <c>.Abstractions</c> suffix goes from <see cref="ContractSuffixes"/>.</para>
    /// </summary>
    public static IReadOnlySet<string> ContractsModules { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "Work", "Inbox", "Sync", "Repositories", "Capture", "Calendar", "Events", "Notifications", "Sessions", "Brain", "Devbook", "DevPc", "Insights", "Factory" };

    /// <summary>The suffixes a module's one contract project ends in: <c>.Contracts</c>, the name
    /// of local ADR 0085 §7, and <c>.Abstractions</c>, the name every module renamed, kept so a
    /// project that comes back under it is still read as a contract project. A module has no other contract project: no
    /// <c>.Contracts.*</c> project (<c>ModuleSurfaceTests</c>).</summary>
    public static IReadOnlyList<string> ContractSuffixes { get; } = [".Contracts", ".Abstractions"];

    /// <summary>Whether <paramref name="projectName"/> is a module's contract project: it ends in
    /// one of <see cref="ContractSuffixes"/>.</summary>
    public static bool IsContractProject(string projectName) =>
        ContractSuffixes.Any(suffix => projectName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>The name of the contract project <paramref name="module"/>
    /// (<c>Backlog.Modules.&lt;Module&gt;</c>) publishes: <c>.Contracts</c> for a module in
    /// <see cref="ContractsModules"/>, else <c>.Abstractions</c>.</summary>
    public static string ContractProjectOf(string module) =>
        module + (ContractsModules.Contains(module["Backlog.Modules.".Length..]) ? ".Contracts" : ".Abstractions");

    /// <summary>A presentation assembly: it renders one area's screens rather
    /// than owning a decision.</summary>
    public static bool IsUserInterface(FileInfo project) =>
        project.Name.EndsWith(".UI.csproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every source file of <c>Backlog.Desktop.Composition</c>, the one copy of
    /// what the two desktop heads compose, read as one text; <see langword="null"/>
    /// when the project is not there.
    /// </summary>
    public static string? DesktopCompositionSource()
    {
        var folder = new DirectoryInfo(Path.Combine(Root.FullName, "src", "App", "Backlog.Desktop.Composition"));

        if (!folder.Exists) return null;

        return string.Join(
            '\n',
            folder.EnumerateFiles("*.cs", SearchOption.AllDirectories)
                .Where(f => !f.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                .OrderBy(f => f.FullName, StringComparer.Ordinal)
                .Select(f => File.ReadAllText(f.FullName)));
    }

    /// <summary>
    /// A composition root's text with the shared registrations it calls read in
    /// after it: the desktop composition when the root calls
    /// <c>AddDesktopComposition(</c>, and the Sqlite registration when what has
    /// been read so far calls <c>AddSqlite(</c>.
    ///
    /// <para>The text-scanning rules ask whether a head that opts into something
    /// also registers what it needs. Once the head hands that registration to a
    /// shared extension the answer lives in the extension's file, so a rule that
    /// read the head alone would fail on a head that is correct — and one that
    /// stopped asking would pass on a shared composition that dropped the line.
    /// Following the call keeps the question and moves where it looks. Only calls
    /// the text actually makes are followed, so a head that composes by hand is
    /// still read by itself.</para>
    /// </summary>
    public static string ComposedText(string rootText)
    {
        var text = rootText;

        if (text.Contains("AddDesktopComposition(", StringComparison.Ordinal))
        {
            text += "\n" + DesktopCompositionSource();
        }

        var sqlite = Path.Combine(Root.FullName, "src", "Infrastructure", "Backlog.Infrastructure.Sqlite", "SqliteRegistration.cs");

        if (text.Contains(".AddSqlite(", StringComparison.Ordinal) && File.Exists(sqlite))
        {
            text += "\n" + File.ReadAllText(sqlite);
        }

        // Each context's stores in backlog.db are registered by its own adapter (local ADR
        // 0085 §8), beside AddSqlite: in its .Adapters project's Sqlite/, or, in a module whose
        // adapters folded in, its Storage/ folder. Work's goal stores register under
        // Goals/Storage/ (local ADR 0097 §1).
        foreach (var (registered, module, project, folder) in new[]
        {
            ("Work", "Work", "Backlog.Modules.Work", "Storage"),
            ("Goals", "Work", "Backlog.Modules.Work", Path.Combine("Goals", "Storage")),
            ("Inbox", "Inbox", "Backlog.Modules.Inbox", "Storage"),
            ("Notifications", "Notifications", "Backlog.Modules.Notifications", "Storage"),
            ("Events", "Events", "Backlog.Modules.Events", "Storage"),
            ("Sessions", "Sessions", "Backlog.Modules.Sessions", "Storage"),
        })
        {
            var registration = Path.Combine(
                Root.FullName, "src", "Modules", module, project, folder, $"{registered}SqliteRegistration.cs");

            if (text.Contains($".Add{registered}Sqlite(", StringComparison.Ordinal) && File.Exists(registration))
            {
                text += "\n" + File.ReadAllText(registration);
            }
        }

        return text;
    }

    /// <summary>
    /// The namespace a project's types are declared in: its <c>RootNamespace</c>
    /// when it sets one, else its own name, which is what MSBuild falls back to.
    /// The desktop's first three contexts kept <c>Backlog.Desktop.UI.*</c> when
    /// they moved into module projects and the later ones did not, so a rule
    /// about a project's namespace asks the project rather than assuming.
    /// </summary>
    public static string RootNamespaceOf(FileInfo project)
    {
        var declared = XDocument.Load(project.FullName)
            .Descendants("RootNamespace")
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);

        return declared ?? Path.GetFileNameWithoutExtension(project.Name);
    }

    /// <summary>
    /// Every file under <paramref name="folder"/> with one of
    /// <paramref name="extensions"/>, leaving out build output: the generated
    /// Razor sources under <c>obj</c> repeat every namespace and call their
    /// component makes, so reading them back would report each file twice.
    /// </summary>
    public static IEnumerable<FileInfo> SourceFilesUnder(DirectoryInfo folder, params string[] extensions) =>
        WrittenFilesUnder(folder).Where(f => extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="folder"/> holds a file somebody wrote. What a rule asks of a
    /// folder that must be gone: git leaves the ignored <c>bin</c> and <c>obj</c> of a removed project
    /// behind, so the folder itself may still be on disk. Any other ignored file, such as one in
    /// <c>TestResults</c>, still counts.</summary>
    public static bool HoldsSource(string folder) =>
        WrittenFilesUnder(new DirectoryInfo(folder)).Any();

    /// <summary>Every file under <paramref name="folder"/> outside build output, of any kind.</summary>
    private static IEnumerable<FileInfo> WrittenFilesUnder(DirectoryInfo folder) =>
        folder.Exists
            ? folder.EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => !f.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            : [];

    /// <summary>A path relative to <see cref="Root"/>, with forward slashes, the
    /// way the exception lists in these tests spell one.</summary>
    public static string RelativePath(FileSystemInfo item) =>
        Path.GetRelativePath(Root.FullName, item.FullName).Replace('\\', '/');

    /// <summary>The parts a module keeps out of the shared library: the <c>.razor</c> files of its
    /// <c>.UI</c> project's <c>Components/</c> folder, each with that folder's repository path and the
    /// namespace its own folder implies (local ADR 0085 §5).</summary>
    public static IEnumerable<(FileInfo File, string Project, string Folder, string Namespace)> ModuleParts() =>
        from project in ProjectsUnder("src", "Modules").Where(IsUserInterface)
        let name = Path.GetFileNameWithoutExtension(project.Name)
        let folder = new DirectoryInfo(Path.Combine(project.Directory!.FullName, "Components"))
        where folder.Exists
        from file in SourceFilesUnder(folder, ".razor")
        where !file.Name.StartsWith('_')
        let below = Path.GetRelativePath(project.Directory!.FullName, file.Directory!.FullName)
        select (file, name, RelativePath(folder), name + "." + below.Replace(Path.DirectorySeparatorChar, '.'));

    public static IEnumerable<string> ReferencedProjectNames(FileInfo project)
    {
        return XDocument.Load(project.FullName)
            .Descendants("ProjectReference")
            .Select(r => (string?)r.Attribute("Include"))
            .Where(include => !string.IsNullOrWhiteSpace(include))
            .Select(include => Path.GetFileNameWithoutExtension(include!.Replace('\\', Path.DirectorySeparatorChar)));
    }
}
