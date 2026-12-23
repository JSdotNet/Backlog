using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Infrastructure knows technology, never a bounded context (local ADR 0085 §9,
/// §5, §8, enforced as §13 names). A project under <c>src/Infrastructure</c>
/// references no module project and is named, foldered and namespaced for a
/// technology; the code that binds a context's port to a technology lives in
/// that context's <c>Backlog.Modules.&lt;Context&gt;.Adapters</c> project, or in
/// adapter folders of the module once it folded (<see cref="Repository.FoldedModules"/>); a
/// module not yet folded sees neither its adapters nor a technology; and Sync's client adapters,
/// <c>Backlog.Modules.Sync.Adapters</c>, reference no module but Sync (local ADR 0085
/// §11) — an owner's decision reaches the exchange as a participant port in
/// <c>Sync.Contracts/Services</c> answered in that owner's <c>.Adapters/Sync</c>.
///
/// <para>Each rule reads both the project files and the compiled assemblies, the
/// way <see cref="ModuleAssemblyReferenceTests"/> does: a module reached through
/// another project's reference is compiled against without a csproj line of its
/// own (the Sqlite adapter's <c>.Abstractions</c> edges were found that way),
/// and a namespace can come out of a <c>RootNamespace</c> rather than a folder.</para>
///
/// <para>The exception lists were a ratchet, seeded with every offender on the
/// day the rules landed and emptied by the <c>+infra-by-technology</c> moves.
/// The ratchet is closed: every infrastructure list is empty, and a new offender fails.</para>
///
/// <para>Plan entry <c>r20-kernel-names-no-context</c> holds <c>src/Core</c> to the naming rule too: the kernel and the component
/// library name no context in a folder or namespace, and no kernel type begins with a context's
/// name. What still does is listed with the reason it stays (<see cref="CoreContextNameExceptions"/>,
/// <see cref="KernelContextTypeExceptions"/>); a new one fails.</para>
/// </summary>
public class InfrastructureKnowsNoContextTests
{
    // The +infra-by-technology plan entries that remove the rows below.
    private const string DevbookMove = "devbook-module-and-adapters";
    private const string SessionsMove = "sessions-module-and-adapters";
    private const string DevPcMove = "devpc-module-and-adapters";
    private const string CaptureMove = "capture-web-and-adapters";
    private const string BrainMove = "brain-module-and-adapters";
    private const string SqliteMove = "sqlite-by-technology";
    private const string FileSystemFoldersMove = "filesystem-context-folders";
    private const string FileSystemWorkspaceMove = "filesystem-workspace-stores";
    private const string SyncMove = "sync-client-adapters";
    private const string CosmosMove = "cosmos-by-technology";
    private const string ProviderFoldersMove = "provider-insights-folders";
    private const string McpMove = "mcp-tool-groups";

    /// <summary>The plan's last move: every row no earlier entry claims, which it
    /// fixes rather than keeps.</summary>
    private const string CloseTheRatchet = "close-infra-ratchet";

    internal static readonly string[] PlanEntries =
    [
        DevbookMove, SessionsMove, DevPcMove, CaptureMove, BrainMove, SqliteMove, FileSystemFoldersMove,
        FileSystemWorkspaceMove, SyncMove, CosmosMove, ProviderFoldersMove, McpMove, CloseTheRatchet
    ];

    /// <summary>
    /// Today's infrastructure-to-module references, one row per edge, read as
    /// <c>Project -&gt; Reference</c>. Replaces the cap and its six wide-adapter
    /// exceptions <see cref="InfrastructureGraphTests"/> used to carry.
    /// </summary>
    internal static readonly (string Project, string Reference, string Reason)[] ModuleReferenceExceptions =
    [
    ];

    /// <summary>
    /// Today's context names inside infrastructure. A row is a whole project
    /// (<c>Backlog.Infrastructure.Sync</c>), which covers every folder and
    /// namespace in it; a project's topmost context folder
    /// (<c>Backlog.Infrastructure.Sqlite/Events</c>), which covers the folders and
    /// namespaces under it; or a namespace no folder explains
    /// (<c>Backlog.Infrastructure.X: Backlog.Infrastructure.X.Events</c>).
    /// </summary>
    internal static readonly (string Name, string Reason)[] ContextNameExceptions =
    [
    ];

    /// <summary>The <c>.Adapters</c> references local ADR 0085 §5 forbids that a move left behind:
    /// none, since Devbook publishes its database read surface in
    /// <c>Backlog.Modules.Devbook.Contracts</c>.</summary>
    internal static readonly (string Project, string Reference, string Reason)[] AdapterReferenceExceptions =
    [
    ];

    /// <summary>No module references an adapter or a technology today, so nothing
    /// is excepted.</summary>
    internal static readonly (string Project, string Reference, string Reason)[] ModuleTechnologyExceptions = [];

    /// <summary>The modules other than Sync that Sync's client adapters reference: none, since the
    /// owners answer Sync's participant ports in their own adapters (local ADR 0085 §11).</summary>
    internal static readonly (string Project, string Reference, string Reason)[] SyncClientModuleExceptions = [];

    private const string SyncClientAdapters = "Backlog.Modules.Sync.Adapters";

    [Fact]
    public void No_infrastructure_project_references_a_module_project()
    {
        var infrastructure = Repository.ProjectsUnder("src", "Infrastructure").ToList();

        Assert.NotEmpty(infrastructure);

        var missing = new List<string>();
        var found = infrastructure
            .SelectMany(project => References(project, missing)
                .Where(IsModuleProject)
                .Select(reference => Edge(Name(project), reference)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            ModuleReferenceExceptions.Select(row => Edge(row.Project, row.Reference)),
            nameof(ModuleReferenceExceptions),
            "An infrastructure project knows technology only (local ADR 0085 §9). Answer the port in the "
            + "context's Backlog.Modules.<Context>.Adapters project instead");
    }

    [Fact]
    public void No_infrastructure_project_folder_or_namespace_names_a_context()
    {
        var contexts = Contexts();
        var infrastructure = Repository.ProjectsUnder("src", "Infrastructure").ToList();

        Assert.NotEmpty(contexts);
        Assert.NotEmpty(infrastructure);

        var missing = new List<string>();
        var found = infrastructure
            .SelectMany(project => ContextNamesIn(project, contexts, missing))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            ContextNameExceptions.Select(row => row.Name),
            nameof(ContextNameExceptions),
            "An infrastructure project, folder or namespace is named for a technology, never for a context "
            + "under src/Modules (local ADR 0085 §9)");
    }

    [Fact]
    public void An_adapters_project_references_only_its_module_and_published_surfaces()
    {
        var missing = new List<string>();
        var found = Repository.ProjectsUnder("src", "Modules")
            .Where(IsAdapters)
            .SelectMany(project => References(project, missing)
                .Where(reference => AdapterReferenceViolation(Name(project), reference) is not null)
                .Select(reference => Edge(Name(project), reference)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            AdapterReferenceExceptions.Select(row => Edge(row.Project, row.Reference)),
            nameof(AdapterReferenceExceptions),
            "A context's .Adapters project references its own module and contract project (.Abstractions or .Contracts), other modules' "
            + "contract projects and .Contracts.*, and technology projects — never another module's "
            + "implementation or .Adapters, and never a .UI (local ADR 0085 §5)");
    }

    [Fact]
    public void A_module_references_neither_its_adapters_nor_a_technology()
    {
        var modules = Repository.ProjectsUnder("src", "Modules").Where(IsModule).ToList();

        Assert.NotEmpty(modules);

        var missing = new List<string>();
        var found = modules
            .SelectMany(project => References(project, missing)
                .Where(reference => Repository.IsFoldedModule(project)
                    ? AdapterReferenceViolation(Name(project), reference) is not null
                    : IsAdaptersOrTechnology(reference))
                .Select(reference => Edge(Name(project), reference)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            ModuleTechnologyExceptions.Select(row => Edge(row.Project, row.Reference)),
            nameof(ModuleTechnologyExceptions),
            "A module declares ports; its .Adapters project answers them over a technology, and the module "
            + "sees neither (local ADR 0085 §5). A module in Repository.FoldedModules holds its adapters in its own "
            + "folders and may reference technology, but what an .Adapters project may not reference it may not either: "
            + "an .Adapters project, a .UI or Backlog.UI.Components, or another module's implementation (§5, §8)");
    }

    /// <summary>
    /// A module in <see cref="Repository.FoldedModules"/> has folded its adapters in, so it has no
    /// <c>.Adapters</c> project left for the project rules to read, and its folder rules stand in for
    /// them (local ADR 0085 §8). Sync's adapters never fold (§11), and every listed adapter folder
    /// exists, so a rename cannot leave the signal scan reading nothing.
    /// </summary>
    [Fact]
    public void A_folded_module_has_no_adapters_project_and_its_adapter_folders_exist()
    {
        Assert.NotEmpty(Repository.FoldedModules);
        Assert.DoesNotContain("Sync", Repository.FoldedModules.Keys);

        foreach (var (module, folders) in Repository.FoldedModules)
        {
            var projects = Repository.ProjectsUnder("src", "Modules", module).ToList();

            Assert.Contains(projects, project => Repository.IsFoldedModule(project));
            Assert.DoesNotContain(projects, IsAdapters);

            var implementation = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Modules", module, ModulesPrefix + module));
            var present = implementation.EnumerateDirectories("*", SearchOption.AllDirectories)
                .Where(folder => !Path.GetRelativePath(implementation.FullName, folder.FullName).Split(Path.DirectorySeparatorChar)[0].Equals("bin", StringComparison.Ordinal)
                              && !Path.GetRelativePath(implementation.FullName, folder.FullName).Split(Path.DirectorySeparatorChar)[0].Equals("obj", StringComparison.Ordinal))
                .Where(folder => folder.EnumerateFiles("*.cs", SearchOption.AllDirectories).Any())
                .Select(folder => folder.Name).ToHashSet(StringComparer.Ordinal);
            Assert.All(folders, folder => Assert.Contains(folder, present));
        }
    }

    [Fact]
    public void Sync_client_adapters_reference_no_module_but_sync()
    {
        var project = Repository.ProjectsUnder("src", "Modules").Single(project => Name(project) == SyncClientAdapters);

        var missing = new List<string>();
        var found = References(project, missing)
            .Where(reference => SyncClientReferenceViolation(reference) is not null)
            .Select(reference => Edge(Name(project), reference))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            SyncClientModuleExceptions.Select(row => Edge(row.Project, row.Reference)),
            nameof(SyncClientModuleExceptions),
            "Sync's client adapters are owner-blind: an owner's decision is a participant port in "
            + "Sync.Contracts/Services answered in the owner's .Adapters/Sync (local ADR 0085 §11)");
    }

    /// <summary>
    /// The context names still carried in <c>src/Core</c>, which plan entry
    /// <c>r20-kernel-names-no-context</c> brings under this rule. A row is keyed the way
    /// <see cref="ContextNameExceptions"/> is. Unlike the infrastructure lists, a row is kept with
    /// the reason it stays rather than emptied by a planned move: most name a reader that may not
    /// reach the owner's <c>.Contracts</c> or <c>.UI</c> (local ADR 0085 §5); the rest name the
    /// step a move still waits on.
    /// </summary>
    internal static readonly (string Name, string Reason)[] CoreContextNameExceptions =
    [
        ("Backlog.SharedKernel/Devbook", KernelDevbookReason),
        ("Backlog.UI.Components/Brain",
            "BrainNoteChip is rendered by the Desktop shell's, Devbook's and Work's screens; one context's .UI may not be "
            + "what three others reference (local ADR 0085 §5)"),
        ("Backlog.UI.Components/Devbook",
            "Devbook's, the Brain's and Work's screens render these chapter components; one context's .UI may not be what "
            + "the others reference (local ADR 0085 §5)"),
        ("Backlog.UI.Components/Capture",
            "read only by the phone's Backlog.Mobile.UI and its stories; it can move to Backlog.Modules.Capture.UI, but the "
            + "phone head does not build on this machine and the Storybook harness references only the library, so the move "
            + "waits for the plan's review-plan entry to file it"),
        ("Backlog.UI.Components/Notifications",
            "read only by Backlog.Modules.Notifications.UI and its stories; it can move there once the Storybook harness may "
            + "reference a module's .UI, which no decision record allows yet, so the move waits for the plan's review-plan "
            + "entry to file it"),
    ];

    /// <summary>
    /// The kernel types outside an excepted folder whose name begins with a context's, kept with their
    /// reason. A new one fails: it belongs in its owner's <c>.Contracts</c>, or under a name no context
    /// owns, as <c>MondayWeek</c> is. A type in a folder <see cref="CoreContextNameExceptions"/>
    /// lists is that row's.
    /// </summary>
    internal static readonly (string Type, string Reason)[] KernelContextTypeExceptions =
    [
        ("BrainNoteAddress",
            "Work.Contracts parses and formats #brain: addresses (FinishedProjectNote, IDevbookReferenceResolver, RepositoryScope); "
            + "a .Contracts project references only the kernel (local ADR 0085 §5)"),
        ("BrainScope",
            "Insights.Contracts (RepositoryFocus) and Backlog.UI.Components (RepositorySelector, BrainNoteChip) read the Brain's "
            + "reserved scope member; neither may reference Backlog.Modules.Brain.Contracts (local ADR 0085 §5)"),
        ("EventsDecorator",
            "the handler pipeline's domain-events step (local ADR 0085 §12), named for domain events, not for the Events context"),
    ];

    private const string KernelDevbookReason =
        "Backlog.UI.Components renders the chapter model (Markdown, Metadata, Layout and Devbook folders), and "
        + "Backlog.Infrastructure.GitHub reads the folder settings, paths, source kinds and review folder; neither may "
        + "reference Backlog.Modules.Devbook.Contracts (local ADR 0085 §5, Nothing_in_core_depends_on_the_solution)";

    private const string KernelName = "Backlog.SharedKernel";

    [Fact]
    public void No_core_project_folder_or_namespace_names_a_context()
    {
        var contexts = Contexts();
        var core = Repository.ProjectsUnder("src", "Core").ToList();

        Assert.NotEmpty(contexts);
        Assert.Contains(core, project => Name(project) == KernelName);

        var missing = new List<string>();
        var found = core
            .SelectMany(project => ContextNamesIn(project, contexts, missing))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            CoreContextNameExceptions.Select(row => row.Name),
            nameof(CoreContextNameExceptions),
            "The kernel and the component library name no context (local ADR 0085 §5): move a kernel type to its "
            + "owner's .Contracts and a component to its context's .UI, or name it for what it is");
    }

    [Fact]
    public void No_kernel_type_is_named_for_a_context()
    {
        var contexts = Contexts();
        var kernel = Repository.ProjectsUnder("src", "Core").Single(project => Name(project) == KernelName);

        var missing = new List<string>();
        var types = CompiledTypes(kernel, missing).ToList();
        AssertBuilt(missing);
        Assert.NotEmpty(types);

        var excusedFolders = CoreContextNameExceptions
            .Where(row => row.Name.StartsWith(KernelName + "/", StringComparison.Ordinal))
            .Select(row => KernelName + "." + row.Name[(KernelName.Length + 1)..].Replace('/', '.'))
            .ToList();

        var found = types
            .Where(type => !excusedFolders.Any(ns => type.Namespace == ns || type.Namespace.StartsWith(ns + ".", StringComparison.Ordinal)))
            .Select(type => type.Name)
            .Where(name => StartsWithAContext(name, contexts))
            .ToHashSet(StringComparer.Ordinal);

        AssertRatchet(
            found,
            KernelContextTypeExceptions.Select(row => row.Type),
            nameof(KernelContextTypeExceptions),
            "A kernel type is named for no context (local ADR 0085 §5): move it to its owner's .Contracts, or name it "
            + "for what it is");
    }

    [Fact]
    public void Every_core_exception_gives_its_reason()
    {
        var unexplained = CoreContextNameExceptions.Select(row => (Key: row.Name, row.Reason))
            .Concat(KernelContextTypeExceptions.Select(row => (Key: row.Type, row.Reason)))
            .Where(row => string.IsNullOrWhiteSpace(row.Reason))
            .Select(row => row.Key)
            .ToList();

        Assert.True(unexplained.Count == 0, "These src/Core exceptions give no reason:\n" + string.Join('\n', unexplained));
    }

    [Theory]
    [InlineData("BrainNoteAddress", true)]
    [InlineData("CalendarWeek", true)]
    [InlineData("IDevbookFolderSource", true)]
    [InlineData("DevPcTool", true)]
    [InlineData("MondayWeek", false)]
    [InlineData("Synchronizer", false)]
    [InlineData("Inboxes", false)]
    [InlineData("IShellNavigation", false)]
    public void A_type_names_a_context_by_its_first_word(string type, bool matches)
    {
        string[] contexts = ["Brain", "Calendar", "Devbook", "DevPc", "Sync", "Inbox"];

        Assert.Equal(matches, StartsWithAContext(type, contexts.ToHashSet(StringComparer.Ordinal)));
    }

    /// <summary>The kernel's own compiled types, nested ones too, as the rule reads them: their
    /// generic arity dropped, and what the compiler generated left out. Fed the kernel itself, it
    /// finds delegates and implicitly internal types a scan of the source would miss.</summary>
    [Fact]
    public void The_kernel_type_scan_reads_the_compiled_assembly()
    {
        var kernel = Repository.ProjectsUnder("src", "Core").Single(project => Name(project) == KernelName);

        var missing = new List<string>();
        var names = CompiledTypes(kernel, missing).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        AssertBuilt(missing);

        Assert.Contains("C4IncludeResolver", names);   // a delegate
        Assert.Contains("DevbookSyncPlace", names);    // a readonly record struct
        Assert.Contains("MondayWeek", names);
        Assert.DoesNotContain(names, name => name.Contains('<') || name.Contains('`'));
    }

    /// <summary>Whether a type's name, an interface's <c>I</c> left off, begins with a context's
    /// name as a whole PascalCase word: <c>DevbookFolder</c> names Devbook's, <c>Inboxes</c> and
    /// <c>Synchronizer</c> name none. A singular (<c>Session</c>, <c>Repository</c>) is not read as
    /// its plural context.</summary>
    internal static bool StartsWithAContext(string type, IReadOnlySet<string> contexts)
    {
        var name = type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1]) ? type[1..] : type;

        return contexts.Any(context =>
            name.StartsWith(context, StringComparison.Ordinal)
            && (name.Length == context.Length || char.IsUpper(name[context.Length])));
    }

    /// <summary>The <c>Backlog.*</c> types a project's built assembly defines, with the namespace
    /// of the outermost type for a nested one.</summary>
    private static IEnumerable<(string Namespace, string Name)> CompiledTypes(FileInfo project, List<string> missing)
    {
        var path = AssemblyOf(project, missing);
        if (path is null) return [];

        using var stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();

        string NamespaceOf(TypeDefinition definition)
        {
            while (definition.GetDeclaringType() is { IsNil: false } outer) definition = metadata.GetTypeDefinition(outer);
            return metadata.GetString(definition.Namespace);
        }

        return [.. metadata.TypeDefinitions
            .Select(handle => metadata.GetTypeDefinition(handle))
            .Select(definition => (Namespace: NamespaceOf(definition), Name: metadata.GetString(definition.Name)))
            .Where(type => type.Namespace.StartsWith("Backlog.", StringComparison.Ordinal))
            .Where(type => !type.Name.Contains('<'))
            .Select(type => (type.Namespace, Name: type.Name.Split('`')[0]))
            .Distinct()];
    }

    /// <summary>A ratchet row that does not say which move removes it is a
    /// permanent exception in disguise.</summary>
    [Fact]
    public void Every_exception_names_the_plan_entry_that_removes_it()
    {
        var reasons = ModuleReferenceExceptions.Select(row => (Key: Edge(row.Project, row.Reference), row.Reason))
            .Concat(ContextNameExceptions.Select(row => (Key: row.Name, row.Reason)))
            .Concat(AdapterReferenceExceptions.Select(row => (Key: Edge(row.Project, row.Reference), row.Reason)))
            .Concat(ModuleTechnologyExceptions.Select(row => (Key: Edge(row.Project, row.Reference), row.Reason)));

        var unnamed = reasons
            .Where(row => !PlanEntries.Any(entry => row.Reason.Contains(entry, StringComparison.Ordinal)))
            .Select(row => row.Key)
            .ToList();

        Assert.True(
            unnamed.Count == 0,
            "These exceptions name no +infra-by-technology entry that removes them:\n" + string.Join('\n', unnamed));
    }

    // The rules above are only as good as the helpers they ask; a helper that
    // stopped finding anything would turn them green. These feed each one the defect.

    [Theory]
    [InlineData("Backlog.Infrastructure.Sync", true)]
    [InlineData("Backlog.Infrastructure.Sqlite/Events", true)]
    [InlineData("Backlog.Infrastructure.NotificationHubs", false)]
    [InlineData("Backlog.Infrastructure.FileSystem/Workspace/SyncPoint", false)]
    [InlineData("Backlog.Infrastructure.FileSystem/Workspace/Notifications/Store", true)]
    public void A_context_matches_a_whole_dot_or_folder_segment_only(string name, bool matches)
    {
        string[] contexts = ["Notifications", "Sync", "Events"];

        Assert.Equal(matches, NamesAContext(name, contexts.ToHashSet(StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Factory", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Sessions.Contracts", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Work.Contracts", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Devbook.Contracts.Search", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Infrastructure.Sqlite", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.SharedKernel", true)]
    [InlineData("Backlog.Modules.Sync.Adapters", "Backlog.Modules.Sync", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Work", false)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.DevPc.Adapters", false)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Factory.UI", false)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.Modules.Devbook.UI", false)]
    [InlineData("Backlog.Modules.Factory.Adapters", "Backlog.UI.Components", false)]
    public void An_adapters_reference_is_judged_by_the_reference_table(string adapters, string reference, bool allowed)
    {
        Assert.Equal(allowed, AdapterReferenceViolation(adapters, reference) is null);
    }

    [Theory]
    [InlineData("Backlog.Modules.Sync.Contracts", true)]
    [InlineData("Backlog.Modules.Sync", true)]
    [InlineData("Backlog.SharedKernel", true)]
    [InlineData("Backlog.Infrastructure.FileSystem", true)]
    [InlineData("Backlog.Modules.Work.Contracts", false)]
    [InlineData("Backlog.Modules.Notifications.Contracts", false)]
    [InlineData("Backlog.Modules.Devbook.Contracts", false)]
    [InlineData("Backlog.Modules.SyncPoint.Abstractions", false)]
    [InlineData("Backlog.Desktop.Composition", false)]
    [InlineData("Backlog.Desktop.UI", false)]
    [InlineData("Backlog.Mobile.UI", false)]
    [InlineData("Backlog.UI.Components", false)]
    [InlineData("Backlog.Aspire.ServiceDefaults", false)]
    public void A_sync_client_reference_passes_only_the_allow_list(string reference, bool allowed)
    {
        Assert.Equal(allowed, SyncClientReferenceViolation(reference) is null);
    }

    [Theory]
    [InlineData("Backlog.Infrastructure.Sqlite", true)]
    [InlineData("Backlog.Modules.Factory.Adapters", true)]
    [InlineData("Backlog.Modules.Inbox.Contracts", false)]
    [InlineData("Backlog.SharedKernel", false)]
    public void A_modules_reference_to_an_adapter_or_technology_is_found(string reference, bool found)
    {
        Assert.Equal(found, IsAdaptersOrTechnology(reference));
    }

    [Fact]
    public void The_ratchet_reports_a_new_offender_and_a_stale_row()
    {
        var failures = RatchetFailures(["A -> B", "C -> D"], ["C -> D", "E -> F"], "List");

        Assert.Equal(2, failures.Count);
        Assert.Contains(failures, line => line.Contains("A -> B", StringComparison.Ordinal) && line.StartsWith("new", StringComparison.Ordinal));
        Assert.Contains(failures, line => line.Contains("E -> F", StringComparison.Ordinal) && line.StartsWith("stale", StringComparison.Ordinal));
    }

    [Fact]
    public void A_namespace_under_a_flagged_folder_is_that_folders_offence()
    {
        Assert.Null(NamespaceOffence(
            "Backlog.Infrastructure.Sqlite", "Backlog.Infrastructure.Sqlite", "Backlog.Infrastructure.Sqlite.Events.Store",
            ["Events"]));
        Assert.Equal(
            "Backlog.Infrastructure.Sqlite: Backlog.Infrastructure.Sqlite.Goals",
            NamespaceOffence("Backlog.Infrastructure.Sqlite", "Backlog.Infrastructure.Sqlite", "Backlog.Infrastructure.Sqlite.Goals", ["Events"]));
    }

    /// <summary>The bounded contexts: the folders under <c>src/Modules</c>, so a
    /// new context is covered with no change here.</summary>
    internal static HashSet<string> Contexts()
    {
        var modules = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Modules"));

        return modules.Exists
            ? modules.EnumerateDirectories().Select(folder => folder.Name).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    /// <summary>Whether a dotted or slashed name has a whole segment that is a
    /// context: <c>NotificationHubs</c> is not <c>Notifications</c>.</summary>
    internal static bool NamesAContext(string name, IReadOnlySet<string> contexts) =>
        name.Split(['.', '/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(contexts.Contains);

    /// <summary>Every context name one infrastructure or core project carries, as the
    /// keys <see cref="ContextNameExceptions"/> uses.</summary>
    private static IEnumerable<string> ContextNamesIn(FileInfo project, IReadOnlySet<string> contexts, List<string> missing)
    {
        var name = Name(project);

        if (NamesAContext(name, contexts))
        {
            yield return name;
            yield break;
        }

        var folder = project.Directory!;
        var flagged = TopmostContextFolders(folder, folder, contexts).ToList();

        foreach (var flaggedFolder in flagged) yield return $"{name}/{flaggedFolder}";

        var root = Repository.RootNamespaceOf(project);
        var namespaces = SourceNamespaces(folder).Concat(CompiledNamespaces(project, missing))
            .Where(ns => NamesAContext(ns, contexts))
            .Distinct(StringComparer.Ordinal);

        foreach (var ns in namespaces)
        {
            var offence = NamespaceOffence(name, root, ns, flagged);
            if (offence is not null) yield return offence;
        }
    }

    /// <summary>The topmost folders under <paramref name="folder"/> that name a
    /// context, relative to <paramref name="projectFolder"/>; what is below one is
    /// that folder's offence, not a new one.</summary>
    private static IEnumerable<string> TopmostContextFolders(DirectoryInfo projectFolder, DirectoryInfo folder, IReadOnlySet<string> contexts)
    {
        foreach (var child in folder.EnumerateDirectories())
        {
            if (child.Name is "bin" or "obj") continue;

            if (contexts.Contains(child.Name))
            {
                yield return Path.GetRelativePath(projectFolder.FullName, child.FullName).Replace('\\', '/');
                continue;
            }

            foreach (var nested in TopmostContextFolders(projectFolder, child, contexts)) yield return nested;
        }
    }

    /// <summary>A context-named namespace as an offence of its own, or
    /// <see langword="null"/> when a flagged folder already explains it: the part
    /// after the root namespace, read as a path, sits in that folder.</summary>
    internal static string? NamespaceOffence(string project, string rootNamespace, string ns, IReadOnlyCollection<string> flaggedFolders)
    {
        if (ns.StartsWith(rootNamespace + ".", StringComparison.Ordinal))
        {
            var path = ns[(rootNamespace.Length + 1)..].Replace('.', '/');

            if (flaggedFolders.Any(folder => path.Equals(folder, StringComparison.Ordinal)
                                          || path.StartsWith(folder + "/", StringComparison.Ordinal)))
            {
                return null;
            }
        }

        return $"{project}: {ns}";
    }

    private static readonly Regex NamespaceDeclaration = new(@"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline);

    private static IEnumerable<string> SourceNamespaces(DirectoryInfo folder) =>
        Repository.SourceFilesUnder(folder, ".cs")
            .SelectMany(file => NamespaceDeclaration.Matches(File.ReadAllText(file.FullName)))
            .Select(match => match.Groups[1].Value);

    /// <summary>The namespaces the compiled assembly declares types in, ours only:
    /// a <c>RootNamespace</c> or a generator can put a type where no folder or
    /// declaration in the source says.</summary>
    private static IEnumerable<string> CompiledNamespaces(FileInfo project, List<string> missing)
    {
        var path = AssemblyOf(project, missing);
        if (path is null) return [];

        using var stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();

        return [.. metadata.TypeDefinitions
            .Select(handle => metadata.GetString(metadata.GetTypeDefinition(handle).Namespace))
            .Where(ns => ns.StartsWith("Backlog.", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>What a project references: its <c>ProjectReference</c> lines and
    /// the <c>Backlog.*</c> assemblies its compiled output was built against.</summary>
    private static IEnumerable<string> References(FileInfo project, List<string> missing) =>
        Repository.ReferencedProjectNames(project)
            .Concat(CompiledReferences(project, missing))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> CompiledReferences(FileInfo project, List<string> missing)
    {
        var path = AssemblyOf(project, missing);
        if (path is null) return [];

        using var stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();

        return [.. metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .Where(name => name.StartsWith("Backlog.", StringComparison.Ordinal))];
    }

    /// <summary>The project's built assembly beside it, in the configuration and
    /// framework this test was built with, or <see langword="null"/> with the
    /// path added to <paramref name="missing"/>.</summary>
    private static string? AssemblyOf(FileInfo project, List<string> missing)
    {
        var path = Path.Combine(project.DirectoryName!, "bin", Configuration, TargetFramework, Name(project) + ".dll");

        if (File.Exists(path)) return path;

        missing.Add($"{Name(project)}: {path}");
        return null;
    }

    /// <summary>Why <paramref name="reference"/> breaks local ADR 0085 §5 for the
    /// <paramref name="adapters"/> project, or <see langword="null"/> when it may
    /// take it. Core, technology and hosting projects are not a context's and
    /// are allowed.</summary>
    internal static string? AdapterReferenceViolation(string adapters, string reference)
    {
        if (reference.Equals("Backlog.UI.Components", StringComparison.OrdinalIgnoreCase)
            || reference.EndsWith(".UI", StringComparison.OrdinalIgnoreCase))
        {
            return "a presentation project";
        }

        if (!reference.StartsWith(ModulesPrefix, StringComparison.Ordinal)) return null;

        var own = ContextOf(adapters);
        var context = ContextOf(reference);
        var module = ModulesPrefix + context;
        var published = Repository.ContractSuffixes.Any(suffix => reference.Equals(module + suffix, StringComparison.Ordinal))
                     || reference.StartsWith(module + ".Contracts.", StringComparison.Ordinal);

        if (published) return null;
        if (context == own && reference.Equals(module, StringComparison.Ordinal)) return null;

        return context == own ? "its own context's adapters, host or other project" : "another module's implementation or adapters";
    }

    /// <summary>Why Sync's client adapters may not take <paramref name="reference"/>, or
    /// <see langword="null"/> when they may. An allow-list (local ADR 0085 §11): the shared kernel,
    /// technology projects and Sync's own projects pass; every other <c>Backlog.*</c> project — any
    /// other context's, published surfaces included, an app or a UI project — is refused. What is
    /// not <c>Backlog.*</c> (the runtime, packages) is not this rule's. The other rules on adapters (local
    /// ADR 0085 §5) still judge the Sync ones.</summary>
    internal static string? SyncClientReferenceViolation(string reference)
    {
        if (!reference.StartsWith("Backlog.", StringComparison.Ordinal)) return null;
        if (reference.Equals("Backlog.SharedKernel", StringComparison.Ordinal)) return null;
        if (reference.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)) return null;

        return reference.StartsWith(ModulesPrefix, StringComparison.Ordinal) && ContextOf(reference) == "Sync"
            ? null
            : reference.StartsWith(ModulesPrefix, StringComparison.Ordinal) ? "another context's project" : "not Sync's, the shared kernel or a technology";
    }

    internal static bool IsAdaptersOrTechnology(string reference) =>
        reference.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)
        || reference.EndsWith(".Adapters", StringComparison.Ordinal);

    private const string ModulesPrefix = "Backlog.Modules.";

    private static string ContextOf(string moduleProject) =>
        moduleProject[ModulesPrefix.Length..].Split('.')[0];

    private static bool IsModuleProject(string reference) =>
        reference.StartsWith(ModulesPrefix, StringComparison.Ordinal);

    private static bool IsAdapters(FileInfo project) =>
        project.Name.EndsWith(".Adapters.csproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>A module and its published contract — not its screens or its
    /// adapters.</summary>
    private static bool IsModule(FileInfo project) =>
        !Repository.IsUserInterface(project)
        && !IsAdapters(project);

    private static string Name(FileInfo project) => Path.GetFileNameWithoutExtension(project.Name);

    private static string Edge(string from, string to) => $"{from} -> {to}";

    private static void AssertBuilt(List<string> missing) =>
        Assert.True(
            missing.Count == 0,
            "These assemblies are not built, so their compiled references cannot be read. Build the solution "
            + $"({Configuration}, {TargetFramework}) before running this test:\n" + string.Join('\n', missing.Distinct()));

    private static void AssertRatchet(IEnumerable<string> found, IEnumerable<string> excepted, string list, string rule)
    {
        var failures = RatchetFailures(found, excepted, list);

        Assert.True(failures.Count == 0, rule + ":\n" + string.Join('\n', failures));
    }

    /// <summary>A new offender with no row, and a row whose offence is gone.</summary>
    internal static List<string> RatchetFailures(IEnumerable<string> found, IEnumerable<string> excepted, string list)
    {
        var offenders = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = excepted.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return
        [
            .. offenders.Except(rows, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)
                .Select(offender => $"new: {offender} — fix it; the ratchet only shrinks"),
            .. rows.Except(offenders, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)
                .Select(row => $"stale: {row} — delete its row from {list}")
        ];
    }

    /// <summary>The folder this test runs from is
    /// <c>bin/&lt;Configuration&gt;/&lt;TargetFramework&gt;</c>; the projects
    /// were built the same way in the same build.</summary>
    private static DirectoryInfo TestOutput { get; } =
        new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    private static string TargetFramework => TestOutput.Name;

    private static string Configuration => TestOutput.Parent!.Name;
}
