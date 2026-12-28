using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Boundary rules for the modular monolith. Modules own domain behaviour; the
/// adapters they need are cross-cutting and live in <c>src/Infrastructure</c>,
/// so a module must never be able to see one — until its adapters fold into it
/// (local ADR 0085 §8, <see cref="Repository.FoldedModules"/>): then a folder rule
/// holds it instead, and nothing under its <c>Domain/</c> folders uses a technology.
///
/// <para>A module folder holds two kinds of project, and only one of them is a
/// module. <see cref="DomainProjects"/> — <c>Backlog.Modules.X</c> and its
/// <c>.Abstractions</c> — own the decision, which is why they declare ports
/// instead of reaching for adapters and why they may not see a sibling context
/// at all. <see cref="PresentationProjects"/> — the <c>.UI</c> projects — own no
/// decision; each renders one context's screens and sits under the module folder
/// because that is the context it renders. Handing a screen an adapter is what a
/// host does, so the rules below say something different about them rather than
/// nothing: a screen may take an adapter, but it still may not reach past
/// another context's published surface into its implementation, and the
/// dependency between a module and its own UI runs one way.</para>
/// </summary>
public class ModuleBoundaryTests
{
    /// <summary>
    /// The cross-context references between module UI projects that
    /// a context's <c>dependencies.md</c> under <c>.devbook/domain/</c> already carries as a relationship, each
    /// with the relationship that justifies it written beside it.
    ///
    /// <para>Adding an entry here is a claim that a dependencies page says these two
    /// contexts talk, and that the reference is the consumer conforming to what
    /// the other publishes rather than reading its internals. If the map does
    /// not say so, the map is the thing to change first — and if the answer is
    /// that the two panes merely want the same data, the data belongs in a
    /// place underneath both of them.</para>
    /// </summary>
    private static readonly (string From, string To, string Relationship)[] AllowedCrossContextUi =
    [
        // One relationship, two references: the Brain's screens are the Brain's
        // feature on Devbook's pane, so Brain.UI conforms to the pane's mode
        // extension point and to the published language it is written in. The
        // edge runs one way; nothing in Devbook references the Brain. The earlier
        // entry — Tasks.UI conforming to the Inbox's published item contract —
        // went when the Inbox got a module of its own and its join moved into an
        // adapter under src/Infrastructure, which is where a cross-context edge
        // belongs unless a pane renders on another context's pane. The next entry
        // needs the context map's say-so in its Relationship, as these have.
        ("Backlog.Modules.Brain.UI", "Backlog.Modules.Devbook.UI",
            "Customer/Supplier: the Brain conforms to the Devbook pane's mode extension point, which Devbook's UI publishes since proposal R21 folded Devbook.Contracts.UI into it (local ADR 0092 §8, ADR 0085 §3; .devbook/domain/devbook/dependencies.md)"),
        ("Backlog.Modules.Brain.UI", "Backlog.Modules.Devbook.Contracts",
            "Customer/Supplier: the Brain answers Devbook's personal-source port, opens repository chapters in its published language and reads its database through the read surface it publishes (local ADR 0092 §8 and §10; .devbook/domain/devbook/dependencies.md)"),
        ("Backlog.Modules.Repositories.UI", "Backlog.Modules.Devbook.Contracts",
            "Customer/Supplier: the repository card's devbook part reads each folder through Devbook's folder source (local ADR 0085 §5; .devbook/domain/repositories/dependencies.md)"),
        ("Backlog.Modules.Repositories.UI", "Backlog.Modules.Devbook.UI",
            "Customer/Supplier: the repository card offers the devbook-source control the Devbook pane offers, DevbookSourceSelection (local ADR 0085 §5; .devbook/domain/repositories/dependencies.md)"),
        ("Backlog.Modules.Repositories.UI", "Backlog.Modules.Sessions.Contracts",
            "Customer/Supplier: the pull requests pane matches a pull request to its session and reads its branch's evidence through Sessions' ports (local ADR 0085 §5; .devbook/domain/repositories/dependencies.md)"),
        ("Backlog.Modules.Factory.UI", "Backlog.Modules.Devbook.UI",
            "Customer/Supplier: the Factory's page conforms to the Devbook pane's supplied-tab extension point (local ADR 0085 §3, ADR 0094 §23; .devbook/domain/devbook/dependencies.md)"),
        ("Backlog.Modules.Insights.UI", "Backlog.Modules.Sessions.Contracts",
            "Customer/Supplier: Sessions owns the Machine and Insights' machine filter reads it through the registry port (local ADR 0085 §3, ADR 0103; .devbook/domain/insights/dependencies.md)"),
    ];

    [Fact]
    public void A_module_never_references_infrastructure()
    {
        var infrastructure = InfrastructureNames();

        Assert.NotEmpty(infrastructure);

        // A module whose adapters folded in references technology by design (local ADR 0085 §8); the
        // folder rule below, Nothing_under_a_folded_modules_Domain_folder_uses_a_technology_namespace, keeps it out of the module's Domain/ instead.
        var offenders = DomainProjects()
            .Where(module => !Repository.IsFoldedModule(module))
            .Where(module => Repository.ReferencedProjectNames(module).Any(infrastructure.Contains))
            .Select(module => module.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Modules declare ports; infrastructure implements them, never the other way round: "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// <c>Backlog.Modules.Sync</c> is the one domain two hosts share — the desktop and the phone
    /// through Sync's contracts, the cloud host on Cosmos DB — so it never folds and references no
    /// <c>Backlog.Infrastructure.*</c> project, nor compiles in one of their files: the client half's
    /// technology stays in <c>Sync.Adapters</c> and the cloud's in the <c>Backlog.Sync.Api</c> host
    /// under <c>src/App</c> (local ADR 0085 §11). The general rule above skips a folded module; this one names Sync and fails if
    /// <see cref="Repository.FoldedModules"/> ever lists it.
    /// </summary>
    [Fact]
    public void The_sync_module_references_no_infrastructure_project()
    {
        var sync = Repository.ProjectsUnder("src", "Modules", "Sync")
            .Single(project => Path.GetFileNameWithoutExtension(project.Name) == "Backlog.Modules.Sync");

        Assert.DoesNotContain("Sync", Repository.FoldedModules.Keys);

        var references = Repository.ReferencedProjectNames(sync).ToList();
        Assert.Contains("Backlog.SharedKernel", references);

        var infrastructure = references
            .Where(reference => reference.StartsWith("Backlog.Infrastructure.", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var linked = XDocument.Load(sync.FullName)
            .Descendants("Compile")
            .Select(compile => (string?)compile.Attribute("Include") ?? string.Empty)
            .Where(include => include.Replace('/', '\\').Contains("\\Infrastructure\\", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(
            infrastructure.Count == 0 && linked.Count == 0,
            "Backlog.Modules.Sync is shared by the desktop's and the cloud's halves and sees no technology project: "
            + string.Join(", ", infrastructure.Concat(linked)));
    }

    /// <summary>
    /// A host lives under <c>src/App</c>, never under <c>src/Modules</c>: no module project uses the
    /// Web SDK. The sync service is <c>src/App/Backlog.Sync.Api</c>, with the Cosmos adapters only
    /// it uses.
    /// </summary>
    [Fact]
    public void No_project_under_the_modules_uses_the_web_sdk()
    {
        var projects = Repository.ProjectsUnder("src", "Modules").ToList();
        Assert.NotEmpty(projects);

        var offenders = projects
            .Where(project => UsesWebSdk(XDocument.Load(project.FullName)))
            .Select(project => project.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A web host is an app head and lives under src/App, not under src/Modules: " + string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("""<Project Sdk="Microsoft.NET.Sdk.Web" />""", true)]
    [InlineData("""<Project><Sdk Name="Microsoft.NET.Sdk.Web" /></Project>""", true)]
    [InlineData("""<Project Sdk="Microsoft.NET.Sdk.Web/11.0.100" />""", true)]
    [InlineData("""<Project><Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk.Web" /></Project>""", true)]
    [InlineData("""<Project Sdk="Microsoft.NET.Sdk" />""", false)]
    [InlineData("""<Project Sdk="Microsoft.NET.Sdk.Razor" />""", false)]
    public void The_web_sdk_is_found_in_either_spelling(string project, bool web)
    {
        Assert.Equal(web, UsesWebSdk(XDocument.Parse(project)));
    }

    /// <summary>Whether the project names the Web SDK, on its root's <c>Sdk</c> attribute (a
    /// version after a slash allowed, several separated by <c>;</c>), on an <c>Sdk</c> element, or
    /// on an <c>Import</c>'s <c>Sdk</c> attribute.</summary>
    private static bool UsesWebSdk(XDocument project)
    {
        static bool IsWeb(string? sdk) =>
            sdk?.Split('/')[0].Trim().Equals("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase) == true;

        var root = project.Root!;
        return ((string?)root.Attribute("Sdk") ?? string.Empty).Split(';').Any(IsWeb)
            || root.Descendants("Sdk").Any(sdk => IsWeb((string?)sdk.Attribute("Name")))
            || root.Descendants("Import").Any(import => IsWeb((string?)import.Attribute("Sdk")));
    }

    /// <summary>
    /// An adapter never takes a presentation project: not the shared component
    /// library and not any <c>.UI</c> project. Nothing asserted this while the MCP
    /// adapter referenced <c>Backlog.UI.Components</c> for the Markdown and metadata
    /// parsers, which pulled the whole Razor class library into the MCP server. The
    /// parsers live in <c>Backlog.SharedKernel</c> now, where an adapter may read them.
    /// </summary>
    [Fact]
    public void Infrastructure_never_references_a_ui_project()
    {
        var infrastructure = Repository.ProjectsUnder("src", "Infrastructure").ToList();

        Assert.NotEmpty(infrastructure);

        var offenders = infrastructure
            .SelectMany(project => Repository.ReferencedProjectNames(project)
                .Where(reference => reference.Equals("Backlog.UI.Components", StringComparison.OrdinalIgnoreCase)
                    || reference.EndsWith(".UI", StringComparison.OrdinalIgnoreCase))
                .Select(reference => $"{project.Name} -> {reference}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "An adapter implements a port; it never renders, so it never needs a presentation project: "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// The other half of <see cref="Infrastructure_never_references_a_ui_project"/>:
    /// the parsers the MCP adapter reads a chapter with are in the kernel, free of
    /// the component framework, and no adapter source still imports a UI namespace —
    /// which a transitive reference would otherwise let compile.
    /// </summary>
    [Fact]
    public void The_markdown_and_metadata_parsers_live_in_the_shared_kernel()
    {
        var kernel = Path.Combine(Repository.Root.FullName, "src", "Core", "Backlog.SharedKernel");

        string[] parsers =
        [
            Path.Combine("Markdown", "MarkdownPreview.cs"),
            Path.Combine("Markdown", "MarkdownFileMetadata.cs"),
            Path.Combine("Metadata", "MetadataReader.cs"),
            Path.Combine("Metadata", "MetadataRecord.cs"),
            Path.Combine("Devbook", "DevbookSchema.cs"),
            Path.Combine("Devbook", "DevbookReference.cs"),
            Path.Combine("Devbook", "DevbookSync.cs"),
            Path.Combine("Devbook", "DevbookFolder.cs"),
        ];

        var missing = parsers.Where(parser => !File.Exists(Path.Combine(kernel, parser))).ToList();

        Assert.True(missing.Count == 0, "Not in Backlog.SharedKernel: " + string.Join(", ", missing));

        var framework = Directory.EnumerateFiles(kernel, "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("Microsoft.AspNetCore", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(kernel, file))
            .ToList();

        Assert.True(
            framework.Count == 0,
            "The kernel is what everything may see, so it carries no component framework: "
            + string.Join(", ", framework));

        var infrastructure = Path.Combine(Repository.Root.FullName, "src", "Infrastructure");

        var importers = Directory.EnumerateFiles(infrastructure, "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadLines(file).Any(line => line.StartsWith("using Backlog.UI.", StringComparison.Ordinal)))
            .Select(file => Path.GetRelativePath(infrastructure, file))
            .ToList();

        Assert.True(
            importers.Count == 0,
            "An adapter imports no UI namespace: " + string.Join(", ", importers));
    }

    /// <summary>
    /// The counterpart for the presentation side. A <c>.UI</c> project is not
    /// declaring a port — it is a screen, and a screen legitimately talks to an
    /// adapter, exactly as the shell and the mobile app do. What it may not do
    /// is skip a sibling context's published surface: that is the same "ask the
    /// module rather than reach past it" line the rule above draws, at the one
    /// place it still applies once the adapter clause is gone.
    ///
    /// <para>Its own module's implementation is left out of this rule rather
    /// than permitted by it: that one is the subject of
    /// <see cref="ModuleSurfaceTests.The_desktop_side_sees_only_the_published_surface"/>,
    /// which forbids it across the whole presentation side at once.</para>
    /// </summary>
    [Fact]
    public void A_module_ui_may_take_an_adapter_but_never_another_modules_implementation()
    {
        var implementations = ImplementationNames();

        Assert.NotEmpty(implementations);

        var offenders = new List<string>();

        foreach (var project in PresentationProjects())
        {
            var self = Path.GetFileNameWithoutExtension(project.Name);

            offenders.AddRange(Repository.ReferencedProjectNames(project)
                .Where(implementations.Contains)
                .Where(reference => !reference.Equals(OwningModuleOf(self), StringComparison.OrdinalIgnoreCase))
                .Select(reference => $"{project.Name} -> {reference}"));
        }

        Assert.True(
            offenders.Count == 0,
            "A screen asks another context through its .Abstractions; referencing the implementation puts "
            + "that context's aggregate and handlers back within reach of a component: "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// A context's UI may render another context's screens only where the
    /// context map says the two contexts talk. Everything not in
    /// <see cref="AllowedCrossContextUi"/> is a pane reaching sideways, which is
    /// how two contexts quietly become one.
    /// </summary>
    [Fact]
    public void A_module_ui_reaches_into_another_context_only_where_the_context_map_says_so()
    {
        var presentation = PresentationProjects().ToList();
        var names = presentation
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(names);

        var offenders = new List<string>();

        foreach (var project in presentation)
        {
            var self = Path.GetFileNameWithoutExtension(project.Name);

            offenders.AddRange(Repository.ReferencedProjectNames(project)
                .Where(names.Contains)
                .Where(reference => !reference.Equals(self, StringComparison.OrdinalIgnoreCase))
                .Where(reference => !IsAllowedCrossContextEdge(self, reference))
                .Select(reference => $"{self} -> {reference}"));
        }

        Assert.True(
            offenders.Count == 0,
            "These context UIs reach into another context without a relationship in "
            + "a .devbook/domain/<context>/dependencies.md to stand on: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// A screen asks its own module and takes whatever adapters it needs; what it
    /// does not do is consume another module's published surface.
    ///
    /// <para>This is the rule the workspace refactor was for. There used to be a
    /// <c>Backlog.Desktop.Workspace</c> project underneath all three contexts,
    /// and because everyone could read it, everyone did: Devbook's panels
    /// took the backlog root store and Tasks' list took the
    /// devbook-folder resolver. Splitting those four types into ports made the
    /// coupling visible, and the obvious next move — port each type into the
    /// module that owns it — would only have converted a shared project into two
    /// crossing references, <c>Devbook.UI -&gt; Backlog.Abstractions</c> and
    /// <c>Backlog.UI -&gt; Devbook.Abstractions</c>. Both are exactly what
    /// <see cref="A_module_ui_reaches_into_another_context_only_where_the_context_map_says_so"/>
    /// forbids between <c>.UI</c> projects, and neither would have tripped it,
    /// because an <c>.Abstractions</c> project is not a <c>.UI</c> project.</para>
    ///
    /// <para>So the answer was to push the join down: an infrastructure adapter
    /// may see both contexts and answer both ports, and each screen asks only its
    /// own module. That is a property nothing asserted until now — this asserts
    /// it. It deliberately says nothing about infrastructure or the shared kernel:
    /// a screen taking an adapter is the subject of the rule above, and the kernel
    /// is what everything may see.</para>
    /// </summary>
    [Fact]
    public void A_module_ui_asks_only_its_own_modules_published_surface()
    {
        var contracts = Repository.ProjectsUnder("src", "Modules")
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .Where(Repository.IsContractProject)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(contracts);

        var offenders = new List<string>();

        foreach (var project in PresentationProjects())
        {
            var self = OwningModuleOf(Path.GetFileNameWithoutExtension(project.Name));

            offenders.AddRange(Repository.ReferencedProjectNames(project)
                .Where(contracts.Contains)
                .Where(reference => !OwningModuleOf(reference).Equals(self, StringComparison.OrdinalIgnoreCase))
                .Where(reference => !IsAllowedCrossContextEdge(Path.GetFileNameWithoutExtension(project.Name), reference))
                .Select(reference => $"{project.Name} -> {reference}"));
        }

        Assert.True(
            offenders.Count == 0,
            "A screen renders one context and asks that context's module. Consuming another module's "
            + "published surface is the same sideways reach as consuming its UI, one layer down where "
            + "the cross-context rule cannot see it — put the join in an adapter that answers both "
            + "modules' ports instead: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// An exception that has stopped being one is worse than no exception list:
    /// it reads as a considered decision while quietly permitting anything.
    /// </summary>
    [Fact]
    public void Every_allowed_cross_context_edge_is_still_a_reference()
    {
        var edges = PresentationProjects()
            .SelectMany(project => Repository.ReferencedProjectNames(project)
                .Select(reference => (From: Path.GetFileNameWithoutExtension(project.Name), To: reference)))
            .ToHashSet();

        Assert.NotEmpty(edges);

        var stale = AllowedCrossContextUi
            .Where(allowed => !edges.Contains((allowed.From, allowed.To)))
            .Select(allowed => $"{allowed.From} -> {allowed.To}")
            .ToList();

        Assert.True(
            stale.Count == 0,
            "These cross-context exceptions no longer describe a reference that exists and should be "
            + "deleted: " + string.Join(", ", stale));
    }

    [Fact]
    public void A_module_never_references_another_module()
    {
        var modules = Repository.ProjectsUnder("src", "Modules").ToList();
        var names = modules.Select(m => Path.GetFileNameWithoutExtension(m.Name)).ToList();

        foreach (var module in DomainProjects())
        {
            var self = Path.GetFileNameWithoutExtension(module.Name);

            var otherModules = Repository.ReferencedProjectNames(module)
                .Where(reference => names.Contains(reference, StringComparer.OrdinalIgnoreCase))
                .Where(reference => !reference.StartsWith(OwningModuleOf(self), StringComparison.OrdinalIgnoreCase))
                // A module and its adapters may take another context's published surface
                // (local ADR 0085 §5); its contract never does.
                .Where(reference => Repository.IsContractProject(self)
                                 || !IsPublishedSurface(reference))
                .ToList();

            Assert.True(
                otherModules.Count == 0,
                $"{module.Name} reaches into another module directly: {string.Join(", ", otherModules)}");
        }
    }

    /// <summary>
    /// The dependency between a module and the screens that show it runs one
    /// way. A module that can see its own <c>.UI</c> project is a module whose
    /// rules can start depending on how they are displayed — and the rule above
    /// would not catch it, because a module's own UI belongs to the same module.
    /// </summary>
    [Fact]
    public void A_modules_domain_projects_never_reference_a_ui_project()
    {
        var presentation = Repository.ProjectsUnder("src", "Modules")
            .Where(Repository.IsUserInterface)
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(presentation);

        var offenders = DomainProjects()
            .SelectMany(module => Repository.ReferencedProjectNames(module)
                .Where(presentation.Contains)
                .Select(reference => $"{module.Name} -> {reference}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "The UI renders the module; the module knows nothing about being rendered: "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// <c>src/Core</c> holds both the shared kernel and the shared component
    /// library. Neither may reference anything outside <c>src/Core</c> — that is
    /// exactly what lets the storybook render the library on its own and lets
    /// every module depend on the kernel without pulling anything else along.
    /// Inside it the edge runs one way: the library renders the kernel's
    /// Markdown and metadata parsers, and the kernel references no project at all.
    /// </summary>
    [Fact]
    public void Nothing_in_core_depends_on_the_solution()
    {
        var core = Repository.ProjectsUnder("src", "Core").ToList();

        Assert.NotEmpty(core);

        foreach (var project in core)
        {
            HashSet<string> allowed = project.Name switch
            {
                "Backlog.UI.Components.csproj" => new(StringComparer.OrdinalIgnoreCase) { "Backlog.SharedKernel" },
                _ => [],
            };

            Assert.True(
                Repository.ReferencedProjectNames(project).All(allowed.Contains),
                $"{project.Name} must stay dependency-free — src/Core is the one thing everything else may reference.");
        }
    }

    /// <summary>
    /// The dependency between the two adapters runs one way:
    /// <c>Backlog.Infrastructure.FileSystem</c> knows about
    /// <c>Backlog.Infrastructure.GitHub</c>, and never the reverse.
    ///
    /// <para>Nothing asserted this until the repository registry moved into the
    /// workspace folder. The GitHub adapter now has to know where that folder is,
    /// and the obvious way to tell it — hand it the <c>WorkspaceSettingsStore</c>
    /// that owns the root — would close the loop and fail the build with a
    /// circular reference. It takes a <c>Func&lt;string&gt;</c> root provider
    /// instead, the same shape both hosts already use for the task database and
    /// the roadmap plan.</para>
    ///
    /// <para>The build would catch the cycle, so this is not what stops it. What
    /// it stops is the fix somebody would reach for next: moving
    /// <c>WorkspaceSettingsStore</c>, or splitting a shared project out from
    /// under both, to make the reference legal. This says the direction is the
    /// decision, not an accident of who was written first.</para>
    /// </summary>
    [Fact]
    public void Backlog_Infrastructure_GitHub_never_reaches_for_the_file_system_adapter()
    {
        const string github = "Backlog.Infrastructure.GitHub";
        const string fileSystem = "Backlog.Infrastructure.FileSystem";

        var projects = Repository.ProjectsUnder("src", "Infrastructure")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        Assert.True(projects.ContainsKey(github), $"{github} is not under src/Infrastructure any more.");
        Assert.True(projects.ContainsKey(fileSystem), $"{fileSystem} is not under src/Infrastructure any more.");

        Assert.DoesNotContain(
            fileSystem,
            Repository.ReferencedProjectNames(projects[github]),
            StringComparer.OrdinalIgnoreCase);

        // And the edge this rule is about still runs the other way. Without this
        // the rule would keep passing after somebody inverted the dependency,
        // green for exactly the wrong reason.
        Assert.Contains(
            github,
            Repository.ReferencedProjectNames(projects[fileSystem]),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The activity cache's two halves sit either side of the same line
    /// <see cref="Backlog_Infrastructure_GitHub_never_reaches_for_the_file_system_adapter"/>
    /// draws, and this says so for the same reason that one does.
    ///
    /// <para>The port — <c>IAgentActivityCache</c> — is declared in
    /// <c>Backlog.Modules.Sessions.Contracts</c> because it is phrased in terms of
    /// <c>AgentActivityRun</c>, which lives there. The half that decides where bytes
    /// land on disk is the Sessions module's <c>FileSystem/</c> folder, over the
    /// workspace root <c>Backlog.Infrastructure.FileSystem</c> knows (local ADR 0085
    /// §8). The build already catches the cycle, so
    /// what this stops is the fix somebody reaches for next: moving the port into
    /// infrastructure, or giving the contracts or the screens a reference to the
    /// file-system adapter, to make one call site legal.</para>
    /// </summary>
    [Fact]
    public void Backlog_Modules_Sessions_never_reaches_for_the_file_system_adapter()
    {
        const string contracts = "Backlog.Modules.Sessions.Contracts";
        const string module = "Backlog.Modules.Sessions";

        var infrastructure = InfrastructureNames();

        Assert.NotEmpty(infrastructure);

        // The module answers its ports over technology, its adapters folded into it (local ADR
        // 0085 §8), so it is the one Sessions project that may reach into src/Infrastructure.
        var sessions = Repository.ProjectsUnder("src", "Modules", "Sessions")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        Assert.Contains(module, sessions.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Backlog.Modules.Sessions.UI", sessions.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(contracts, sessions.Keys, StringComparer.OrdinalIgnoreCase);

        var offenders = sessions
            .Where(project => !project.Key.Equals(module, StringComparison.OrdinalIgnoreCase))
            .SelectMany(project => Repository.ReferencedProjectNames(project.Value)
                .Where(infrastructure.Contains)
                .Select(reference => $"{project.Value.Name} -> {reference}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "The Sessions contracts declare the cache port; the module's file-system folder implements it, never the "
            + "other way round: " + string.Join(", ", offenders));

        // And the edge this rule is about still runs the other way: the module that
        // answers the port reaches the file system and the port's contracts. Without
        // this the rule would keep passing after somebody inverted the dependency and
        // moved the port, green for exactly the wrong reason.
        var moduleReferences = Repository.ReferencedProjectNames(sessions[module]).ToList();

        Assert.Contains(contracts, moduleReferences, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Backlog.Infrastructure.FileSystem", moduleReferences, StringComparer.OrdinalIgnoreCase);
        Assert.True(
            File.Exists(Path.Combine(sessions[module].DirectoryName!, "FileSystem", "AgentActivityCache.cs")),
            "The activity cache's file-system half is not in the Sessions module's FileSystem/ folder.");
    }

    /// <summary>
    /// The Sessions module holds its rules and its disk readers, and its <c>.UI</c> project is
    /// a screen and nothing else.
    ///
    /// <para>The rules above let a <c>.UI</c> project take an adapter; none of them asks
    /// whether it <em>is</em> one, and for a while this one was — the transcript
    /// readers and the delivery-run stores sat in
    /// <c>Backlog.Modules.Sessions.UI/Adapters</c>. They moved to
    /// <c>Backlog.Infrastructure.Sessions</c>, which split by local ADR 0085 §8 to §10: the
    /// rules into <c>Backlog.Modules.Sessions</c>, the transcript formats into
    /// <c>Backlog.Infrastructure.Claude</c> and <c>Backlog.Infrastructure.Copilot</c>, the
    /// rest into a <c>Backlog.Modules.Sessions.Adapters</c> project, which has since folded
    /// into the module (local ADR 0085 §8). This pins it: the folder is gone and no file in
    /// the screen project opens a file or starts a process; the rules sit at the module's
    /// root; no adapters project or adapter test project comes back; the module answers its
    /// published surface, is composed by both hosts and is in the solution and its filter; and
    /// <c>Backlog.Infrastructure.Sessions</c> is gone.</para>
    /// </summary>
    [Fact]
    public void Backlog_Modules_Sessions_UI_is_a_screen_and_Backlog_Modules_Sessions_holds_its_adapters()
    {
        const string module = "Backlog.Modules.Sessions";
        const string moduleTests = "Backlog.Modules.Sessions.UnitTests";

        var screen = new DirectoryInfo(Path.Combine(
            Repository.Root.FullName, "src", "Modules", "Sessions", "Backlog.Modules.Sessions.UI"));

        Assert.True(screen.Exists, $"{screen.FullName} is not where the Sessions screens live any more.");
        Assert.False(
            Repository.HoldsSource(Path.Combine(screen.FullName, "Adapters")),
            "Backlog.Modules.Sessions.UI/Adapters is back: the readers belong in " + module + ".");

        var diskOrProcess = new System.Text.RegularExpressions.Regex(
            @"\b(File|Directory|FileInfo|DirectoryInfo|FileStream|Process|ProcessStartInfo)\s*[.(]|using\s+System\.Diagnostics\s*;");

        var offenders = screen.EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => diskOrProcess.IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => file.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Backlog.Modules.Sessions.UI reads the disk or starts a process: " + string.Join(", ", offenders));

        Assert.DoesNotContain(
            Repository.ProjectsUnder("src", "Infrastructure"),
            project => Path.GetFileNameWithoutExtension(project.Name) == "Backlog.Infrastructure.Sessions");

        var sessions = Repository.ProjectsUnder("src", "Modules", "Sessions")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        Assert.True(sessions.ContainsKey(module), $"{module} is not under src/Modules/Sessions.");
        Assert.DoesNotContain(sessions.Keys, name => name.EndsWith(".Adapters", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            Repository.ProjectsUnder("tests"),
            project => Path.GetFileNameWithoutExtension(project.Name) == "Backlog.Modules.Sessions.Adapters.UnitTests");

        // Which question to ask, how a question is relayed and when an alert is raised
        // are the module's rules (local ADR 0085 §10), at its root beside its use cases and
        // never in an adapter folder.
        foreach (var rule in new[] { "ValidationQuestions.cs", "SessionAlertPublisher.cs", "QuestionRelayEscalation.cs", "CapacityReader.cs" })
        {
            Assert.True(
                File.Exists(Path.Combine(sessions[module].DirectoryName!, rule)),
                $"{rule} is a Sessions rule, so it belongs at the root of {module}.");
        }

        var references = Repository.ReferencedProjectNames(sessions[module]).ToList();

        Assert.Contains("Backlog.Modules.Sessions.Contracts", references, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Backlog.Modules.Sessions.UI", references, StringComparer.OrdinalIgnoreCase);

        foreach (var host in new[] { ("src", "App", "Backlog.Desktop"), ("src", "Harness", "Backlog.Desktop.WebHarness") })
        {
            var project = Repository.ProjectsUnder(host.Item1, host.Item2)
                .Single(candidate => Path.GetFileNameWithoutExtension(candidate.Name) == host.Item3);

            Assert.Contains(module, Repository.ReferencedProjectNames(project), StringComparer.OrdinalIgnoreCase);
        }

        var solution = Repository.SolutionProjects();
        var filter = File.ReadAllText(Path.Combine(Repository.Root.FullName, "Backlog.WithoutAppHeads.slnf"));

        foreach (var name in new[] { module, moduleTests })
        {
            Assert.Contains($"\\{name}.csproj\"", solution, StringComparison.Ordinal);
            Assert.Contains($"\\\\{name}.csproj\"", filter, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Events is one module trio (local ADR 0101 §7, local ADR 0085 §5): <c>Backlog.Modules.Events</c>,
    /// its <c>.Contracts</c> and its <c>.UI</c>, its adapters folded into the module (local ADR 0085
    /// §8). The implementation references nothing under <c>src/Modules</c> but its own Contracts and
    /// the published surfaces its joins read — Tasks' contracts, for the task target, and Sync's,
    /// for the exchange's wire copies — and no other project under <c>src/Modules</c> references the
    /// implementation, nor does an <c>.Adapters</c> project come back. The generic rules above hold
    /// the rest; this pins the trio, and its place in the solution and the filter CI builds.
    /// </summary>
    [Fact]
    public void Backlog_Modules_Events_is_one_trio_that_no_other_module_references()
    {
        const string module = "Backlog.Modules.Events";
        const string abstractions = "Backlog.Modules.Events.Contracts";
        const string ui = "Backlog.Modules.Events.UI";
        const string tests = "Backlog.Modules.Events.UnitTests";

        var modules = Repository.ProjectsUnder("src", "Modules")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        foreach (var name in new[] { module, abstractions, ui })
        {
            Assert.True(modules.ContainsKey(name), $"{name} is not under src/Modules/Events.");
            Assert.Equal("Events", modules[name].Directory!.Parent!.Name);
        }

        Assert.False(modules.ContainsKey(module + ".Adapters"), $"{module}.Adapters is folded into {module} (local ADR 0085 §8).");

        var reachedFromTheModule = Repository.ReferencedProjectNames(modules[module])
            .Where(modules.ContainsKey)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.Equal(
            [abstractions, "Backlog.Modules.Sync.Contracts", "Backlog.Modules.Work.Contracts"],
            reachedFromTheModule,
            StringComparer.OrdinalIgnoreCase);

        var referencingTheModule = modules.Values
            .Where(project => Repository.ReferencedProjectNames(project).Contains(module, StringComparer.OrdinalIgnoreCase))
            .Select(project => project.Name)
            .ToList();

        Assert.True(
            referencingTheModule.Count == 0,
            $"{module} is referenced from inside src/Modules; another context reads Events through its .Contracts: "
            + string.Join(", ", referencingTheModule));

        var solution = Repository.SolutionProjects();
        var filter = File.ReadAllText(Path.Combine(Repository.Root.FullName, "Backlog.WithoutAppHeads.slnf"));

        foreach (var name in new[] { module, abstractions, ui, tests })
        {
            Assert.Contains($"\\{name}.csproj\"", solution, StringComparison.Ordinal);
            Assert.Contains($"\\\\{name}.csproj\"", filter, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Calendar is one module trio (local ADR 0099): <c>Backlog.Modules.Calendar</c>, its
    /// <c>.Contracts</c> and its <c>.UI</c>. Its adapters folded into the module (local ADR 0085
    /// §8), so the module reaches, under <c>src/Modules</c>, its own Contracts and the published
    /// surfaces it draws from — Work's and Events' contracts, never their implementations — while
    /// the UI reaches only the Calendar's own Contracts, and the Contracts reach nothing there at
    /// all. And no project under <c>src/Modules</c> outside the Calendar's folder references any of
    /// the three: the sources do not know the Calendar draws them.
    /// </summary>
    [Fact]
    public void Backlog_Modules_Calendar_is_one_trio_that_no_other_module_references()
    {
        const string module = "Backlog.Modules.Calendar";
        const string contracts = "Backlog.Modules.Calendar.Contracts";
        const string ui = "Backlog.Modules.Calendar.UI";
        const string tests = "Backlog.Modules.Calendar.UnitTests";
        string[] trio = [module, contracts, ui];

        var modules = Repository.ProjectsUnder("src", "Modules")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        foreach (var name in trio)
        {
            Assert.True(modules.ContainsKey(name), $"{name} is not under src/Modules/Calendar.");
            Assert.Equal("Calendar", modules[name].Directory!.Parent!.Name);
        }

        Assert.False(modules.ContainsKey("Backlog.Modules.Calendar.Adapters"), "Backlog.Modules.Calendar.Adapters is back; the Calendar's adapters sit in the module (local ADR 0085 §8).");

        Assert.Equal(
            [contracts, EventsContracts, "Backlog.Modules.Work.Contracts"],
            Repository.ReferencedProjectNames(modules[module]).Where(modules.ContainsKey).Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        Assert.Equal([contracts], Repository.ReferencedProjectNames(modules[ui]).Where(modules.ContainsKey), StringComparer.OrdinalIgnoreCase);

        Assert.DoesNotContain(Repository.ReferencedProjectNames(modules[contracts]), modules.ContainsKey);

        var referencingTheTrio = modules.Values
            .Where(project => project.Directory!.Parent!.Name != "Calendar")
            .Where(project => Repository.ReferencedProjectNames(project).Any(name => trio.Contains(name, StringComparer.OrdinalIgnoreCase)))
            .Select(project => project.Name)
            .ToList();

        Assert.True(
            referencingTheTrio.Count == 0,
            "A project under src/Modules references the Calendar; no source context knows the Calendar draws it: "
            + string.Join(", ", referencingTheTrio));

        var solution = Repository.SolutionProjects();
        var filter = File.ReadAllText(Path.Combine(Repository.Root.FullName, "Backlog.WithoutAppHeads.slnf"));

        foreach (var name in new[] { module, contracts, ui, tests })
        {
            Assert.Contains($"\\{name}.csproj\"", solution, StringComparison.Ordinal);
            Assert.Contains($"\\\\{name}.csproj\"", filter, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The join between Capture and the Inbox runs through Capture's own <c>Inbox/</c> folder
    /// and nowhere else (local ADR 0085 §8: the context that declares the port owns the join): it
    /// answers Capture's <c>ICaptureDelivery</c> and hands what a run produces to the Inbox through
    /// the Inbox's <em>published</em> intake, never its implementation.
    ///
    /// <para>The generic rules already forbid a module seeing another's implementation. What they
    /// cannot say is which surface of the Inbox Capture is allowed to see, and that is the line this
    /// draws: the delivery is a translation between two contexts, and a translation that reached
    /// into the Inbox's aggregate would be a second place the Inbox's rules could be bypassed. The
    /// feeds and pages it reads are <c>Backlog.Infrastructure.Web</c>'s, which knows no context
    /// (local ADR 0085 §9); <c>Backlog.Infrastructure.Capture</c> and
    /// <c>Backlog.Modules.Capture.Adapters</c> are gone.</para>
    /// </summary>
    [Fact]
    public void Capture_answers_its_delivery_port_through_the_inboxes_published_surface()
    {
        const string captureModule = "Backlog.Modules.Capture";
        const string inboxContracts = "Backlog.Modules.Inbox.Contracts";
        const string inboxModule = "Backlog.Modules.Inbox";
        const string web = "Backlog.Infrastructure.Web";

        var infrastructure = Repository.ProjectsUnder("src", "Infrastructure")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        Assert.False(infrastructure.ContainsKey("Backlog.Infrastructure.Capture"), "Backlog.Infrastructure.Capture is back under src/Infrastructure.");
        Assert.True(infrastructure.ContainsKey(web), $"{web} is not under src/Infrastructure.");

        var capture = Repository.ProjectsUnder("src", "Modules", "Capture")
            .ToDictionary(project => Path.GetFileNameWithoutExtension(project.Name), StringComparer.OrdinalIgnoreCase);

        Assert.False(capture.ContainsKey("Backlog.Modules.Capture.Adapters"), "Backlog.Modules.Capture.Adapters is back; Capture's adapters sit in the module (local ADR 0085 §8).");
        Assert.True(capture.ContainsKey(captureModule), $"{captureModule} is not under src/Modules/Capture.");

        var references = Repository.ReferencedProjectNames(capture[captureModule]).ToList();

        Assert.Contains(web, references, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(inboxContracts, references, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(inboxModule, references, StringComparer.OrdinalIgnoreCase);

        var delivery = Path.Combine(capture[captureModule].DirectoryName!, "Inbox", "InboxCaptureDelivery.cs");
        Assert.True(File.Exists(delivery), "Capture's delivery into the Inbox is not in its Inbox/ folder.");
    }

    /// <summary>
    /// Events' cross-context joins are answered in its own module,
    /// under <c>FileSystem/</c> (local ADR 0085 §8), through Tasks' <em>published</em> surface and
    /// Events' own ports (local ADR 0101 §3). The Calendar's Events layer is the Calendar's own
    /// join, in its own module; the Calendar scan below holds it there.
    ///
    /// <para>A project-reference rule does not draw this line on its own: the joins sit in the
    /// Events module, so <c>KnowledgeEvent</c> and <c>IKnowledgeEventRepository</c> compile
    /// inside <c>FileSystem/</c>. The joins have no business with either — a task target that
    /// reached for the repository would be a second writer of an event behind Events' rules. So
    /// this reads the compiled module assembly: no type in that namespace names a type of the
    /// <c>Backlog.Modules.Events</c> assembly outside <c>FileSystem/</c> in its base type, interfaces,
    /// fields, properties, or method and constructor signatures. The assembly is read from where its own build put it,
    /// as <see cref="ModuleAssemblyReferenceTests"/> reads the modules; a missing one fails and
    /// says to build first.</para>
    /// </summary>
    [Fact]
    public void The_events_joins_answer_through_the_events_published_surface()
    {
        var reached = TypesNamedFrom(
            "Backlog.Modules.Events",
            "Backlog.Modules.Events.FileSystem",
            out var scanned);

        Assert.Contains("EventsTaskTarget", scanned);
        Assert.DoesNotContain("EventsCalendarEvents", scanned);

        // The adapters do answer Events: through its published task target port.
        Assert.Contains(reached, entry =>
            entry.Assembly.Equals(EventsAbstractions, StringComparison.OrdinalIgnoreCase)
            && entry.Type.EndsWith(".IEventTaskTarget", StringComparison.Ordinal));

        // A type of the assembly being read is named with no assembly: the module's own, which a
        // join may name only when it is another join of FileSystem/.
        var offenders = reached
            .Where(entry => entry.Assembly.Length == 0
                && !entry.Type.StartsWith("Backlog.Modules.Events.FileSystem.", StringComparison.Ordinal))
            .Select(entry => $"{entry.Member} names {entry.Type}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Backlog.Modules.Events.FileSystem reads the Events implementation; it reads {EventsAbstractions} only:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>
    /// The scan above is only as good as its reach: one that read no signature would pass on
    /// any adapter. The SQLite repository behind Events, in Events' own <c>Storage/</c> (local ADR
    /// 0085 §8), is the one place that must name the Events implementation, so the same scan
    /// over it has to find it.
    /// </summary>
    [Fact]
    public void The_events_surface_scan_finds_the_implementation_where_it_is_named()
    {
        var reached = TypesNamedFrom(
            "Backlog.Modules.Events",
            "Backlog.Modules.Events.Storage",
            out var scanned);

        Assert.Contains("SqliteKnowledgeEventRepository", scanned);
        Assert.Contains(reached, entry =>
            entry.Assembly.Length == 0
            && entry.Type.EndsWith(".IKnowledgeEventRepository", StringComparison.Ordinal));
    }

    /// <summary>
    /// The Calendar's Plans layer, working week, Events layer and Tasks layer are answered in its
    /// own module, under <c>FileSystem/</c> (local ADR 0085 §8),
    /// through the Calendar's own read ports and the <em>published</em> surfaces of Roadmap, Events and
    /// Tasks (local ADR 0099 §2, local ADR 0099 §2) — never their implementations. The same
    /// compiled-assembly scan as the events joins above: a reference that brought an
    /// implementation in transitively would compile without a csproj line of its own.
    /// </summary>
    [Fact]
    public void The_calendars_joins_answer_its_layers_through_published_surfaces()
    {
        var reached = TypesNamedFrom(
            "Backlog.Modules.Calendar",
            "Backlog.Modules.Calendar.FileSystem",
            out var scanned);

        Assert.Contains("RoadmapCalendarPlans", scanned);
        Assert.Contains("RoadmapCalendarCapacity", scanned);
        Assert.Contains("EventsCalendarEvents", scanned);
        Assert.Contains("TasksCalendarTasks", scanned);

        // The joins do answer the Calendar: through its own read ports, declared in the module
        // beside the use cases that read through them (a type of the assembly being read is
        // named with no assembly).
        foreach (var port in new[] { ".ICalendarPlanReads", ".ICalendarEventReads", ".ICalendarTaskReads" })
        {
            Assert.Contains(reached, entry =>
                entry.Member.EndsWith(".(interface)", StringComparison.Ordinal)
                && entry.Assembly.Length == 0
                && entry.Type.EndsWith(port, StringComparison.Ordinal));
        }

        // The events adapter reads Events through its published use case's handler, which answers
        // the published read record. (A signature names a nested request by its namespace and its
        // own name alone, so the record is what the scan can tell apart.)
        Assert.Contains(reached, entry =>
            entry.Assembly.Equals(EventsAbstractions, StringComparison.OrdinalIgnoreCase)
            && entry.Type.EndsWith(".DecidedEventDto", StringComparison.Ordinal));

        // The tasks adapter reads Tasks through the published use cases' handlers, which answer
        // the published read record. (A signature names a nested request by its namespace and
        // its own name alone, so the record is what the scan can tell apart.)
        Assert.Contains(reached, entry =>
            entry.Assembly.Equals("Backlog.Modules.Work.Contracts", StringComparison.OrdinalIgnoreCase)
            && entry.Type.EndsWith(".Tasks.TaskView", StringComparison.Ordinal));

        string[] forbidden = ["Backlog.Modules.Work", EventsImplementation];
        var offenders = reached
            .Where(entry => forbidden.Contains(entry.Assembly, StringComparer.OrdinalIgnoreCase))
            .Select(entry => $"{entry.Member} names {entry.Type}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Backlog.Modules.Calendar.FileSystem reads Work's or Events' implementation; it reads the "
            + "Calendar's ports and the published surfaces of Work and Events only:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>
    /// The Calendar's write handlers, in the module's own namespace, send the owning context's
    /// <em>published</em> commands — Work's due-date, planned-hours and plan-import use cases —
    /// and never reach Work's or Events' implementation (local ADR 0085 §7, local ADR 0099 §2).
    /// </summary>
    [Fact]
    public void The_calendars_handlers_send_only_published_commands()
    {
        var reached = TypesNamedFrom(
            "Backlog.Modules.Calendar",
            "Backlog.Modules.Calendar",
            out var scanned);

        Assert.Contains("StartShelfPlanHandler", scanned);
        Assert.Contains("MoveTaskDueHandler", scanned);
        Assert.Contains("SetDayHoursHandler", scanned);
        Assert.Contains(reached, entry =>
            entry.Assembly.Equals("Backlog.Modules.Work.Contracts", StringComparison.OrdinalIgnoreCase)
            && entry.Type.EndsWith(".Tasks.TaskView", StringComparison.Ordinal));

        string[] forbidden = ["Backlog.Modules.Work", EventsImplementation];
        var offenders = reached
            .Where(entry => forbidden.Contains(entry.Assembly, StringComparer.OrdinalIgnoreCase))
            .Select(entry => $"{entry.Member} names {entry.Type}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Calendar use case reads Work's or Events' implementation; it sends their published use cases only:\n"
            + string.Join('\n', offenders));
    }

    private const string EventsImplementation = "Backlog.Modules.Events";

    private const string EventsAbstractions = "Backlog.Modules.Events.Contracts";

    /// <summary>The contracts project the Calendar reads Events through.</summary>
    private const string EventsContracts = EventsAbstractions;

    /// <summary>
    /// Every type the types of <paramref name="ns"/> (and the types nested in them) name in
    /// their base type, interfaces, fields, properties and method signatures, each with the
    /// assembly it comes from, read off the compiled <paramref name="assembly"/> without
    /// loading it. <paramref name="scanned"/> is the names of the top-level types read.
    /// </summary>
    private static List<(string Member, string Assembly, string Type)> TypesNamedFrom(
        string assembly,
        string ns,
        out List<string> scanned)
    {
        var project = Repository.ProjectsUnder("src", "Infrastructure")
            .Concat(Repository.ProjectsUnder("src", "Modules"))
            .Single(candidate => Path.GetFileNameWithoutExtension(candidate.Name).Equals(assembly, StringComparison.OrdinalIgnoreCase));
        var testOutput = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var path = Path.Combine(project.DirectoryName!, "bin", testOutput.Parent!.Name, testOutput.Name, assembly + ".dll");

        Assert.True(
            File.Exists(path),
            $"{assembly} is not built, so its signatures cannot be read. Build the solution "
            + $"({testOutput.Parent.Name}, {testOutput.Name}) before running this test: {path}");

        using var stream = File.OpenRead(path);
        using var image = new System.Reflection.PortableExecutable.PEReader(stream);
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(image);
        var names = new SignatureNames(metadata);

        var reached = new List<(string Member, string Assembly, string Type)>();
        scanned = [];

        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            if (!string.Equals(OuterNamespace(metadata, type), ns, StringComparison.Ordinal)) continue;

            var typeName = metadata.GetString(type.Name);
            if (type.GetDeclaringType().IsNil) scanned.Add(typeName);

            void Add(string member, string signature)
            {
                foreach (var (from, name) in SignatureNames.Parse(signature)) reached.Add(($"{typeName}.{member}", from, name));
            }

            if (!type.BaseType.IsNil) Add("(base)", names.Of(type.BaseType));

            foreach (var implemented in type.GetInterfaceImplementations())
            {
                Add("(interface)", names.Of(metadata.GetInterfaceImplementation(implemented).Interface));
            }

            foreach (var fieldHandle in type.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);
                Add(metadata.GetString(field.Name), field.DecodeSignature(names, null));
            }

            foreach (var propertyHandle in type.GetProperties())
            {
                var property = metadata.GetPropertyDefinition(propertyHandle);
                var signature = property.DecodeSignature(names, null);
                Add(metadata.GetString(property.Name), string.Join(' ', [signature.ReturnType, .. signature.ParameterTypes]));
            }

            foreach (var methodHandle in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                var signature = method.DecodeSignature(names, null);
                Add(metadata.GetString(method.Name), string.Join(' ', [signature.ReturnType, .. signature.ParameterTypes]));
            }
        }

        return reached;
    }

    /// <summary>The namespace of <paramref name="type"/>, or of the type it is nested in —
    /// a nested type, such as a closure the compiler wrote, carries none of its own.</summary>
    private static string OuterNamespace(System.Reflection.Metadata.MetadataReader metadata, System.Reflection.Metadata.TypeDefinition type)
    {
        while (!type.GetDeclaringType().IsNil) type = metadata.GetTypeDefinition(type.GetDeclaringType());
        return metadata.GetString(type.Namespace);
    }

    /// <summary>
    /// Writes each type a signature names as <c>[assembly]Namespace.Name</c>, generic
    /// arguments and element types included, so <see cref="Parse"/> can list every type
    /// and the assembly it comes from. A type defined in the assembly being read is
    /// written with an empty assembly.
    /// </summary>
    private sealed class SignatureNames(System.Reflection.Metadata.MetadataReader metadata)
        : System.Reflection.Metadata.ISignatureTypeProvider<string, object?>
    {
        private static readonly System.Text.RegularExpressions.Regex Named =
            new(@"\[(?<assembly>[^\]]*)\](?<type>[A-Za-z0-9_.`+<>]+?)(?=[\[\]<>,&* ]|$)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        public static IEnumerable<(string Assembly, string Type)> Parse(string signature) =>
            Named.Matches(signature).Select(match => (match.Groups["assembly"].Value, match.Groups["type"].Value));

        public string Of(System.Reflection.Metadata.EntityHandle handle) => handle.Kind switch
        {
            System.Reflection.Metadata.HandleKind.TypeDefinition => GetTypeFromDefinition(metadata, (System.Reflection.Metadata.TypeDefinitionHandle)handle, 0),
            System.Reflection.Metadata.HandleKind.TypeReference => GetTypeFromReference(metadata, (System.Reflection.Metadata.TypeReferenceHandle)handle, 0),
            System.Reflection.Metadata.HandleKind.TypeSpecification => GetTypeFromSpecification(metadata, null, (System.Reflection.Metadata.TypeSpecificationHandle)handle, 0),
            _ => string.Empty
        };

        public string GetTypeFromDefinition(System.Reflection.Metadata.MetadataReader reader, System.Reflection.Metadata.TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return $"[]{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
        }

        public string GetTypeFromReference(System.Reflection.Metadata.MetadataReader reader, System.Reflection.Metadata.TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var scope = type.ResolutionScope;

            // A nested type is scoped by the type it is nested in: its assembly is that one's.
            var outer = type;
            while (scope.Kind == System.Reflection.Metadata.HandleKind.TypeReference)
            {
                outer = reader.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)scope);
                scope = outer.ResolutionScope;
            }

            var assembly = scope.Kind == System.Reflection.Metadata.HandleKind.AssemblyReference
                ? reader.GetString(reader.GetAssemblyReference((System.Reflection.Metadata.AssemblyReferenceHandle)scope).Name)
                : string.Empty;

            return $"[{assembly}]{reader.GetString(outer.Namespace)}.{reader.GetString(type.Name)}";
        }

        public string GetTypeFromSpecification(System.Reflection.Metadata.MetadataReader reader, object? genericContext, System.Reflection.Metadata.TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetPrimitiveType(System.Reflection.Metadata.PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, System.Reflection.Metadata.ArrayShape shape) => elementType + "[,]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetGenericInstantiation(string genericType, System.Collections.Immutable.ImmutableArray<string> typeArguments) =>
            $"{genericType}<{string.Join(',', typeArguments)}>";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetFunctionPointerType(System.Reflection.Metadata.MethodSignature<string> signature) =>
            string.Join(' ', [signature.ReturnType, .. signature.ParameterTypes]);

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => $"{unmodifiedType} {modifier}";
    }

    /// <summary>
    /// The sessions pane injects the cheap port and only the cheap port.
    ///
    /// <para><c>IAgentSessionSource</c> stats files; <c>IAgentActivitySource</c> reads
    /// their bodies — hundreds of megabytes for a week of transcripts on the machine
    /// this was measured on. The list of sessions must never pay that to draw a row,
    /// and the obvious tidy-up is to fold activity into the catalog so there is one
    /// read. This is what says no: two ports means the pane cannot accidentally ask,
    /// and a pane that grew a second injection would be asking.</para>
    ///
    /// <para>Both halves are asserted. Only checking that the expensive port is absent
    /// would pass on a pane that had stopped injecting anything at all, and only
    /// checking the cheap one is there would pass on a pane that injected both.</para>
    /// </summary>
    [Fact]
    public void The_sessions_pane_injects_only_the_port_that_costs_a_file_stat()
    {
        var pane = new FileInfo(Path.Combine(
            Repository.Root.FullName,
            "src", "Modules", "Sessions", "Backlog.Modules.Sessions.UI", "SessionsPane.razor"));

        Assert.True(pane.Exists, $"{pane.FullName} is not where the sessions pane lives any more.");

        var markup = File.ReadAllText(pane.FullName);

        Assert.Contains("@inject IAgentSessionSource", markup, StringComparison.Ordinal);

        Assert.DoesNotContain("IAgentActivitySource", markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// The projects that own the decision: the module library and its published
    /// contract. Everything the module rules were written for.
    /// </summary>
    private static IEnumerable<FileInfo> DomainProjects() =>
        Repository.ProjectsUnder("src", "Modules")
            .Where(project => !Repository.IsUserInterface(project) && !IsAdapters(project));

    /// <summary>A context's adapters: it answers the module's ports over a
    /// technology, so it is not a domain project. What it may reference is local
    /// ADR 0085 §5, which <see cref="InfrastructureKnowsNoContextTests"/> holds.</summary>
    private static bool IsAdapters(FileInfo project) =>
        project.Name.EndsWith(".Adapters.csproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>Another context's published surface: its contract project, <c>.Contracts</c> or
    /// the <c>.Abstractions</c> not yet renamed, or a <c>.Contracts.*</c> project, which a module
    /// may take (local ADR 0085 §5).</summary>
    private static bool IsPublishedSurface(string reference) =>
        Repository.IsContractProject(reference)
        || reference.Contains(".Contracts.", StringComparison.OrdinalIgnoreCase);

    /// <summary>The projects that render one context's screens.</summary>
    private static IEnumerable<FileInfo> PresentationProjects() =>
        Repository.ProjectsUnder("src", "Modules").Where(Repository.IsUserInterface);

    private static HashSet<string> InfrastructureNames() =>
        Repository.ProjectsUnder("src", "Infrastructure")
            .Select(p => Path.GetFileNameWithoutExtension(p.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A module's implementation project: the one whose name is the
    /// module's name and nothing else. <c>.Abstractions</c> is the contract and
    /// <c>.UI</c> is a screen; only this one holds the aggregate and the
    /// handlers.</summary>
    private static HashSet<string> ImplementationNames() =>
        Repository.ProjectsUnder("src", "Modules")
            .Select(p => Path.GetFileNameWithoutExtension(p.Name))
            .Where(name => name.Split('.').Length == 3)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsAllowedCrossContextEdge(string from, string to) =>
        AllowedCrossContextUi.Any(allowed =>
            allowed.From.Equals(from, StringComparison.OrdinalIgnoreCase)
            && allowed.To.Equals(to, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// <c>Backlog.Modules.Work.Contracts</c> and friends belong to the same
    /// module as <c>Backlog.Modules.Work</c>; only the first three segments identify it.
    /// </summary>
    private static string OwningModuleOf(string projectName)
    {
        var parts = projectName.Split('.');
        return parts.Length >= 3 ? string.Join('.', parts[..3]) : projectName;
    }

    // The folder rule that stands in for the project rules once a module's adapters fold in (local
    // ADR 0085 §8, §13): the module references technology, so only this keeps it out of the domain.
    // Nothing under a Domain/ folder of a module in Repository.FoldedModules uses a SQLite, MCP, HTTP or
    // file-system namespace, or the module's own adapter folders.
    //
    // A source scan cannot hold this alone: ImplicitUsings brings System.IO and System.Net.Http into
    // every file, so File.ReadAllText compiles under Domain/ with no using to find. So this reads the
    // compiled module, the way the scans above do, and reaches past signatures into the method bodies:
    // every type a ...Domain type names in its base type, interfaces, fields, properties, method
    // signatures, locals, attributes and IL. The namespace stands for the folder, which
    // Every_file_under_a_folded_modules_Domain_folder_declares_a_Domain_namespace holds.

    /// <summary>The technology namespaces a domain never uses, by prefix.</summary>
    internal static readonly string[] TechnologyNamespaces =
    [
        // SQLite
        "Microsoft.Data.Sqlite", "SQLitePCL",
        // MCP
        "ModelContextProtocol",
        // HTTP
        "System.Net.Http", "Microsoft.Extensions.Http", "Microsoft.AspNetCore", "Polly",
        // The file system
        "System.IO",
        // Every technology project: Sqlite, Mcp, FileSystem, GitHub and the rest (local ADR 0085 §9)
        "Backlog.Infrastructure",
    ];

    /// <summary>The one type under a technology namespace a domain may name: <c>Path</c> only does
    /// string arithmetic on a path and touches no disk.</summary>
    private static readonly string[] AllowedInDomain = ["System.IO.Path"];

    [Fact]
    public void Nothing_under_a_folded_modules_Domain_folder_uses_a_technology_namespace()
    {
        Assert.NotEmpty(Repository.FoldedModules);

        var offenders = new List<string>();
        foreach (var (module, adapterFolders) in Repository.FoldedModules)
        {
            var assembly = "Backlog.Modules." + module;
            var used = TypesUsedBy(assembly, IsDomainNamespace, out var scanned);

            // Such a module's scan finds only the rule catalog JSdotNet.Domain generates into every
            // assembly that references it, so it holds the module to having no Domain/ folder instead.
            if (Repository.FoldedModulesWithoutADomain.ContainsKey(module))
            {
                var domainFolder = Path.Combine(Repository.Root.FullName, "src", "Modules", module, assembly, "Domain");
                Assert.False(Repository.HoldsSource(domainFolder), $"{assembly} has a Domain/ folder now; take it off Repository.FoldedModulesWithoutADomain.");
                continue;
            }

            Assert.NotEmpty(scanned);

            offenders.AddRange(used
                .Where(entry => TechnologyViolation(entry.Type, assembly, adapterFolders) is not null)
                .Select(entry => $"{assembly}: {entry.Member} uses {entry.Type} ({TechnologyViolation(entry.Type, assembly, adapterFolders)})")
                .Distinct(StringComparer.Ordinal));
        }

        Assert.True(
            offenders.Count == 0,
            "A domain uses no technology: storage, MCP tools, HTTP clients and file access sit in the module's "
            + "adapter folders, behind a port the domain declares (local ADR 0085 §8):\n" + string.Join('\n', offenders));
    }

    /// <summary>The scan reads method bodies, not only signatures: Work's task store opens its connection
    /// and runs its commands inside its methods, so the same scan over <c>Tasks/Storage/</c> finds SQLite,
    /// and over <c>FileSystem/</c> finds the file system.</summary>
    [Fact]
    public void The_domain_scan_finds_technology_where_the_adapters_use_it()
    {
        var storage = TypesUsedBy("Backlog.Modules.Work", ns => ns == "Backlog.Modules.Work.Tasks.Storage", out var storageTypes);
        Assert.Contains("SqliteTaskRepository", storageTypes);
        Assert.Contains(storage, entry => entry.Type.StartsWith("Microsoft.Data.Sqlite.", StringComparison.Ordinal));

        var files = TypesUsedBy("Backlog.Modules.Work", ns => ns == "Backlog.Modules.Work.FileSystem", out _);
        Assert.Contains(files, entry => TechnologyViolation(entry.Type, "Backlog.Modules.Work", []) is not null
                                     && entry.Type.StartsWith("System.IO.", StringComparison.Ordinal));
    }

    /// <summary>The scan judges a <c>…Domain</c> namespace, so every file under a folded module's
    /// <c>Domain/</c> folder declares one: the folder and the namespace are the same set of code.</summary>
    [Fact]
    public void Every_file_under_a_folded_modules_Domain_folder_declares_a_Domain_namespace()
    {
        var files = Repository.FoldedModules.Keys
            .SelectMany(module => Repository.SourceFilesUnder(new DirectoryInfo(
                Path.Combine(Repository.Root.FullName, "src", "Modules", module, "Backlog.Modules." + module)), ".cs"))
            .Where(file => Repository.RelativePath(file).Split('/').Contains("Domain"))
            .ToList();

        Assert.NotEmpty(files);

        var offenders = files
            .Where(file => DeclaredNamespaceLine.Match(File.ReadAllText(file.FullName)) is not { Success: true } match
                        || !IsDomainNamespace(match.Groups[1].Value))
            .Select(Repository.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A file under Domain/ declares its folder's namespace, ending in or passing through .Domain:\n"
            + string.Join('\n', offenders));
    }

    [Fact]
    public void The_il_reader_steps_over_a_switch_and_reads_the_token_after_it()
    {
        // switch (2 targets), ldtoken 0x02000005, constrained. 0x02000007, ret: Release builds switch
        // on an async state machine. The targets are 0xA7, no opcode, so a reader that lands in them throws.
        byte[] il =
        [
            0x45, 0x02, 0x00, 0x00, 0x00, 0xA7, 0xA7, 0xA7, 0xA7, 0xA7, 0xA7, 0xA7, 0xA7,
            0xD0, 0x05, 0x00, 0x00, 0x02,
            0xFE, 0x15, 0x07, 0x00, 0x00, 0x02,
            0x2A,
        ];

        Assert.Equal([0x02000005, 0x02000007], IlTokens(il));
    }

    [Fact]
    public void The_il_reader_knows_and_sizes_every_opcode_ecma_335_defines()
    {
        // Each real opcode with an operand of 0xA7 bytes (no opcode, so a reader that stops short
        // throws), then ldtoken 0x02000009, which a reader that skips too far misreads. A switch gets
        // one target. The prefix1–7 and prefixref entries are encoding markers, not instructions.
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (OpCode)field.GetValue(null)!)
            .Where(code => code.OpCodeType != OpCodeType.Nternal)
            .ToList();

        Assert.True(codes.Count > 200, $"OpCodes listed only {codes.Count} opcodes.");

        foreach (var code in codes)
        {
            var bytes = new List<byte>();
            if (code.Size == 2) bytes.Add(0xFE);
            bytes.Add(unchecked((byte)code.Value));
            bytes.AddRange(code.OperandType is OperandType.InlineSwitch
                ? [0x01, 0x00, 0x00, 0x00, 0xA7, 0xA7, 0xA7, 0xA7]
                : Enumerable.Repeat((byte)0xA7, OperandSize(code.OperandType)));
            bytes.AddRange([0xD0, 0x09, 0x00, 0x00, 0x02]);

            Assert.True(IlTokens([.. bytes])[^1] == 0x02000009, $"{code.Name} was misread.");
        }
    }

    [Theory]
    [InlineData("Microsoft.Data.Sqlite.SqliteConnection", true)]
    [InlineData("ModelContextProtocol.Server.McpServerToolAttribute", true)]
    [InlineData("System.Net.Http.HttpClient", true)]
    [InlineData("System.IO.File", true)]
    [InlineData("Backlog.Infrastructure.FileSystem.AtomicFile", true)]
    [InlineData("Backlog.Infrastructure.GitHub.GitHubIntegration", true)]
    [InlineData("Backlog.Modules.Work.Tasks.Storage.SqliteTaskRepository", true)]
    [InlineData("Backlog.Modules.Work.Mcp.WorkMcpTools", true)]
    [InlineData("System.IO.Path", false)]
    [InlineData("System.IOExtensions", false)]
    [InlineData("Backlog.Modules.Work.Tasks.Domain.TaskItem", false)]
    [InlineData("Backlog.Modules.Sync.Contracts.Services.ITaskReplication", false)]
    [InlineData("JSdotNet.Results.Result", false)]
    public void A_type_is_a_technology_by_its_namespace(string type, bool technology) =>
        Assert.Equal(technology, TechnologyViolation(type, "Backlog.Modules.Work", Repository.FoldedModules["Work"]) is not null);

    private static bool IsDomainNamespace(string ns) => ns.Split('.').Contains("Domain", StringComparer.Ordinal);

    /// <summary>Why a domain may not name <paramref name="type"/>, or <see langword="null"/> when it may.</summary>
    private static string? TechnologyViolation(string type, string assembly, string[] adapterFolders)
    {
        if (AllowedInDomain.Contains(type, StringComparer.Ordinal)) return null;

        var technology = TechnologyNamespaces.FirstOrDefault(ns =>
            type.StartsWith(ns + ".", StringComparison.Ordinal));
        if (technology is not null) return "technology namespace " + technology;

        if (!type.StartsWith(assembly + ".", StringComparison.Ordinal)) return null;
        var folder = type[(assembly.Length + 1)..].Split('.')[..^1].FirstOrDefault(segment => adapterFolders.Contains(segment, StringComparer.Ordinal));
        return folder is null ? null : $"the module's {folder}/ adapter folder";
    }

    /// <summary>
    /// Every type the types in a namespace <paramref name="inScope"/> accepts (and the types nested in
    /// them) use, read off the compiled <paramref name="assembly"/>: their base type, interfaces, fields,
    /// properties, method signatures, locals, custom attributes and every type, member and method token
    /// in their IL. Each is written <c>Namespace.Name</c>, nested types by their outer type's namespace.
    /// <paramref name="scanned"/> is the names of the top-level types read.
    /// </summary>
    private static List<(string Member, string Type)> TypesUsedBy(string assembly, Func<string, bool> inScope, out List<string> scanned)
    {
        var project = Repository.ProjectsUnder("src", "Modules")
            .Single(candidate => Path.GetFileNameWithoutExtension(candidate.Name).Equals(assembly, StringComparison.OrdinalIgnoreCase));
        var testOutput = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var path = Path.Combine(project.DirectoryName!, "bin", testOutput.Parent!.Name, testOutput.Name, assembly + ".dll");

        Assert.True(
            File.Exists(path),
            $"{assembly} is not built, so its code cannot be read. Build the solution "
            + $"({testOutput.Parent.Name}, {testOutput.Name}) before running this test: {path}");

        using var stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();
        var names = new SignatureNames(metadata);

        var used = new List<(string Member, string Type)>();
        scanned = [];

        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            if (!inScope(OuterNamespace(metadata, type))) continue;

            var typeName = metadata.GetString(type.Name);
            if (type.GetDeclaringType().IsNil) scanned.Add(typeName);

            void Add(string member, string signature)
            {
                foreach (var (_, name) in SignatureNames.Parse(signature)) used.Add(($"{typeName}.{member}", name));
            }

            void AddAttributes(string member, CustomAttributeHandleCollection attributes)
            {
                foreach (var attribute in attributes)
                {
                    Add(member + " (attribute)", TokenTypes(metadata, names, metadata.GetCustomAttribute(attribute).Constructor));
                }
            }

            if (!type.BaseType.IsNil) Add("(base)", names.Of(type.BaseType));
            AddAttributes("(type)", type.GetCustomAttributes());

            foreach (var implemented in type.GetInterfaceImplementations())
            {
                Add("(interface)", names.Of(metadata.GetInterfaceImplementation(implemented).Interface));
            }

            foreach (var fieldHandle in type.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);
                var fieldName = metadata.GetString(field.Name);
                Add(fieldName, field.DecodeSignature(names, null));
                AddAttributes(fieldName, field.GetCustomAttributes());
            }

            foreach (var propertyHandle in type.GetProperties())
            {
                var property = metadata.GetPropertyDefinition(propertyHandle);
                var propertyName = metadata.GetString(property.Name);
                var signature = property.DecodeSignature(names, null);
                Add(propertyName, string.Join(' ', [signature.ReturnType, .. signature.ParameterTypes]));
                AddAttributes(propertyName, property.GetCustomAttributes());
            }

            foreach (var methodHandle in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                var methodName = metadata.GetString(method.Name);
                var signature = method.DecodeSignature(names, null);
                Add(methodName, string.Join(' ', [signature.ReturnType, .. signature.ParameterTypes]));
                AddAttributes(methodName, method.GetCustomAttributes());

                if (method.RelativeVirtualAddress == 0) continue;

                var body = image.GetMethodBody(method.RelativeVirtualAddress);
                if (!body.LocalSignature.IsNil)
                {
                    var locals = metadata.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(names, null);
                    Add(methodName + " (locals)", string.Join(' ', locals));
                }

                foreach (var token in IlTokens(body.GetILContent().AsSpan()))
                {
                    Add(methodName + " (body)", TokenTypes(metadata, names, MetadataTokens.EntityHandle(token)));
                }
            }
        }

        return used;
    }

    /// <summary>The types a metadata token in IL or an attribute names: a type itself, a member's
    /// declaring type, a generic method's instantiation.</summary>
    private static string TokenTypes(MetadataReader metadata, SignatureNames names, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification:
                return names.Of(handle);
            case HandleKind.MemberReference:
                var parent = metadata.GetMemberReference((MemberReferenceHandle)handle).Parent;
                return parent.Kind is HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification
                    ? names.Of(parent)
                    : string.Empty;
            case HandleKind.MethodDefinition:
                return names.Of(metadata.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType());
            case HandleKind.FieldDefinition:
                return names.Of(metadata.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType());
            case HandleKind.MethodSpecification:
                var specification = metadata.GetMethodSpecification((MethodSpecificationHandle)handle);
                return string.Join(' ', [TokenTypes(metadata, names, specification.Method), .. specification.DecodeSignature(names, null)]);
            default:
                return string.Empty;
        }
    }

    /// <summary>The operand types of every IL opcode ECMA-335 defines, read off <see cref="OpCodes"/>
    /// rather than a hand list, so no opcode can be missing.</summary>
    private static readonly Dictionary<short, OperandType> Operands = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value, code => code.OperandType);

    /// <summary>How many operand bytes follow an opcode of <paramref name="type"/>; a
    /// <c>switch</c>'s are counted from its target count by the caller.</summary>
    internal static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        // InlineBrTarget, InlineField, InlineI, InlineMethod, InlineSig, InlineString, InlineSwitch's
        // count, InlineTok, InlineType, ShortInlineR.
        _ => 4,
    };

    /// <summary>The metadata tokens an IL stream names: the operands of the field, method, type and
    /// token instructions. An opcode outside ECMA-335 means the reader lost its place, and says so.</summary>
    internal static IReadOnlyList<int> IlTokens(ReadOnlySpan<byte> il)
    {
        var tokens = new List<int>();
        var offset = 0;
        while (offset < il.Length)
        {
            var at = offset;
            int first = il[offset++];
            var code = first == 0xFE ? unchecked((short)(0xFE00 | il[offset++])) : (short)first;

            if (!Operands.TryGetValue(code, out var type))
            {
                throw new InvalidDataException($"IL byte 0x{code & 0xFFFF:X} at offset {at} is no ECMA-335 opcode: the reader lost its place.");
            }

            if (type is OperandType.InlineSwitch)
            {
                // The target count, then four bytes per target.
                var targets = BinaryPrimitives.ReadInt32LittleEndian(il[offset..]);
                offset += 4 + 4 * targets;
                continue;
            }

            if (type is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType)
            {
                tokens.Add(BinaryPrimitives.ReadInt32LittleEndian(il[offset..]));
            }

            offset += OperandSize(type);
        }

        return tokens;
    }

    private static readonly Regex DeclaredNamespaceLine = new(@"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline);
}
