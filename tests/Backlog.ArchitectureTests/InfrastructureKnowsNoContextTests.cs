using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Infrastructure knows technology, never a bounded context (local ADR 0074 §1,
/// §2, §4, enforced as §5 names). A project under <c>src/Infrastructure</c>
/// references no module project and is named, foldered and namespaced for a
/// technology; the code that binds a context's port to a technology lives in
/// that context's <c>Backlog.Modules.&lt;Context&gt;.Adapters</c> project; and a
/// module sees neither its adapters nor a technology.
///
/// <para>Each rule reads both the project files and the compiled assemblies, the
/// way <see cref="ModuleAssemblyReferenceTests"/> does: a module reached through
/// another project's reference is compiled against without a csproj line of its
/// own (the Sqlite adapter's <c>.Abstractions</c> edges were found that way),
/// and a namespace can come out of a <c>RootNamespace</c> rather than a folder.</para>
///
/// <para>The exception lists are a ratchet. They were seeded with every offender
/// on the day the rules landed, each row naming the <c>+infra-by-technology</c>
/// plan entry that removes it. A new offender fails, and so does a row whose
/// offence is gone: each move deletes its own rows, and
/// <see cref="CloseTheRatchet"/> leaves every list empty.</para>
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

    private const string ProviderReason =
        "A provider project keeps only its client; its Insights/, Repositories/ and Inbox port adapters move to "
        + "the consuming context's .Adapters — " + ProviderFoldersMove + ".";

    private const string FileSystemReason =
        "FileSystem's context folders move to their consumers' .Adapters (" + FileSystemFoldersMove + ") and its "
        + "Workspace/ stores to their owners' .Adapters; after " + FileSystemWorkspaceMove + " FileSystem references no module.";

    private const string UnplannedReason =
        "No move in the plan names this project; " + CloseTheRatchet + " moves its port adapter to the consuming "
        + "context's .Adapters rather than keep the row.";

    /// <summary>
    /// Today's infrastructure-to-module references, one row per edge, read as
    /// <c>Project -&gt; Reference</c>. Replaces the cap and its six wide-adapter
    /// exceptions <see cref="InfrastructureGraphTests"/> used to carry.
    /// </summary>
    internal static readonly (string Project, string Reference, string Reason)[] ModuleReferenceExceptions =
    [
        ("Backlog.Infrastructure.AzureFoundry", "Backlog.Modules.Inbox.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.AzureFoundry", "Backlog.Modules.Insights.Abstractions", ProviderReason),

        ("Backlog.Infrastructure.AzureMaps", "Backlog.Modules.Events", UnplannedReason),
        ("Backlog.Infrastructure.AzureMaps", "Backlog.Modules.Events.Abstractions", UnplannedReason),

        ("Backlog.Infrastructure.BlobStorage", "Backlog.Modules.Sync", UnplannedReason),
        ("Backlog.Infrastructure.BlobStorage", "Backlog.Modules.Sync.Abstractions", UnplannedReason),
        ("Backlog.Infrastructure.NotificationHubs", "Backlog.Modules.Sync", UnplannedReason),
        ("Backlog.Infrastructure.WebPubSub", "Backlog.Modules.Sync", UnplannedReason),
        ("Backlog.Infrastructure.WebPubSub", "Backlog.Modules.Sync.Abstractions", UnplannedReason),
        ("Backlog.Infrastructure.Cosmos", "Backlog.Modules.Sync",
            "The Cosmos replica stores move to Backlog.Modules.Sync.Api.Adapters — " + CosmosMove + "."),
        ("Backlog.Infrastructure.Cosmos", "Backlog.Modules.Sync.Abstractions",
            "The Cosmos replica stores move to Backlog.Modules.Sync.Api.Adapters — " + CosmosMove + "."),

        ("Backlog.Infrastructure.Brain", "Backlog.Modules.Brain.Abstractions", "The Brain project leaves — " + BrainMove + "."),
        ("Backlog.Infrastructure.Brain", "Backlog.Modules.Devbook.Abstractions", "The Brain project leaves — " + BrainMove + "."),
        ("Backlog.Infrastructure.Brain", "Backlog.Modules.Inbox.Abstractions", "The Brain project leaves — " + BrainMove + "."),
        ("Backlog.Infrastructure.Brain", "Backlog.Modules.Events.Abstractions", "The Brain project leaves — " + BrainMove + "."),
        ("Backlog.Infrastructure.Brain", "Backlog.Modules.Work.Abstractions", "The Brain project leaves — " + BrainMove + "."),

        ("Backlog.Infrastructure.Capture", "Backlog.Modules.Capture", "Capture becomes Infrastructure.Web and Capture's adapters — " + CaptureMove + "."),
        ("Backlog.Infrastructure.Capture", "Backlog.Modules.Capture.Abstractions", "Capture becomes Infrastructure.Web and Capture's adapters — " + CaptureMove + "."),
        ("Backlog.Infrastructure.Capture", "Backlog.Modules.Inbox.Abstractions", "Capture becomes Infrastructure.Web and Capture's adapters — " + CaptureMove + "."),
        ("Backlog.Infrastructure.Capture", "Backlog.Modules.Events.Abstractions", "Capture becomes Infrastructure.Web and Capture's adapters — " + CaptureMove + "."),

        ("Backlog.Infrastructure.Claude", "Backlog.Modules.Insights.Abstractions", ProviderReason),

        ("Backlog.Infrastructure.DevPc", "Backlog.Modules.DevPc.Abstractions", "The DevPc project leaves — " + DevPcMove + "."),
        ("Backlog.Infrastructure.DevPc", "Backlog.Modules.Work.Abstractions", "The DevPc project leaves — " + DevPcMove + "."),

        ("Backlog.Infrastructure.Devbook", "Backlog.Modules.Devbook.Abstractions", "The Devbook project leaves — " + DevbookMove + "."),
        ("Backlog.Infrastructure.Devbook", "Backlog.Modules.Work.Abstractions", "The Devbook project leaves — " + DevbookMove + "."),
        ("Backlog.Infrastructure.Devbook", "Backlog.Modules.Notifications.Abstractions", "The Devbook project leaves — " + DevbookMove + "."),

        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Work", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Work.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Goals.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Inbox.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Events.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Calendar.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Insights.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Sessions.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Capture.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.DevPc.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Repositories.Abstractions", FileSystemReason),
        ("Backlog.Infrastructure.FileSystem", "Backlog.Modules.Devbook.Abstractions", FileSystemReason),

        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Devbook.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Sessions.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Insights.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Sync.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Work.Abstractions", ProviderReason),
        ("Backlog.Infrastructure.GitHub", "Backlog.Modules.Repositories.Abstractions", ProviderReason),

        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Work.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Devbook.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Brain.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Inbox.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Sessions.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Goals.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Notifications.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),
        ("Backlog.Infrastructure.Mcp", "Backlog.Modules.Events.Abstractions", "Each tool group moves to its module's .Adapters/Mcp — " + McpMove + "."),

        ("Backlog.Infrastructure.Sessions", "Backlog.Modules.Devbook.Abstractions", "The Sessions project leaves — " + SessionsMove + "."),
        ("Backlog.Infrastructure.Sessions", "Backlog.Modules.Notifications.Abstractions", "The Sessions project leaves — " + SessionsMove + "."),
        ("Backlog.Infrastructure.Sessions", "Backlog.Modules.Sessions.Abstractions", "The Sessions project leaves — " + SessionsMove + "."),
        ("Backlog.Infrastructure.Sessions", "Backlog.Modules.Work.Abstractions", "The Sessions project leaves — " + SessionsMove + "."),

        ("Backlog.Infrastructure.SpecManager", "Backlog.Modules.Work", UnplannedReason),
        ("Backlog.Infrastructure.SpecManager", "Backlog.Modules.Work.Abstractions", UnplannedReason),
        ("Backlog.Infrastructure.SpecManager", "Backlog.Modules.Notifications.Abstractions", UnplannedReason),
        ("Backlog.Infrastructure.SpecManager", "Backlog.Modules.Sessions.Abstractions", UnplannedReason),

        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Work", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Goals", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Inbox", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Sessions.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Notifications", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Events", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Work.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Goals.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Inbox.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Notifications.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite", "Backlog.Modules.Events.Abstractions", "Each repository and its DDL move to its context's .Adapters/Sqlite — " + SqliteMove + "."),

        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Sync.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Work", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Inbox.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Work.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Goals.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Devbook.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Notifications.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Sessions.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
        ("Backlog.Infrastructure.Sync", "Backlog.Modules.Events.Abstractions", "Infrastructure.Sync becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),
    ];

    /// <summary>
    /// Today's context names inside infrastructure. A row is a whole project
    /// (<c>Backlog.Infrastructure.Brain</c>), which covers every folder and
    /// namespace in it; a project's topmost context folder
    /// (<c>Backlog.Infrastructure.Sqlite/Events</c>), which covers the folders and
    /// namespaces under it; or a namespace no folder explains
    /// (<c>Backlog.Infrastructure.X: Backlog.Infrastructure.X.Events</c>).
    /// </summary>
    internal static readonly (string Name, string Reason)[] ContextNameExceptions =
    [
        ("Backlog.Infrastructure.Brain", "The project leaves — " + BrainMove + "."),
        ("Backlog.Infrastructure.Capture", "The project becomes Backlog.Infrastructure.Web — " + CaptureMove + "."),
        ("Backlog.Infrastructure.DevPc", "The project leaves — " + DevPcMove + "."),
        ("Backlog.Infrastructure.Devbook", "The project leaves — " + DevbookMove + "."),
        ("Backlog.Infrastructure.Sessions", "The project leaves — " + SessionsMove + "."),
        ("Backlog.Infrastructure.Sync", "The project becomes Backlog.Modules.Sync.Adapters — " + SyncMove + "."),

        ("Backlog.Infrastructure.AzureFoundry/Insights", ProviderReason),
        ("Backlog.Infrastructure.Claude/Insights", ProviderReason),
        ("Backlog.Infrastructure.GitHub/Insights", ProviderReason),
        ("Backlog.Infrastructure.GitHub/Repositories", ProviderReason),

        ("Backlog.Infrastructure.Cosmos/Notifications", "The replica store moves to Backlog.Modules.Sync.Api.Adapters — " + CosmosMove + "."),
        ("Backlog.Infrastructure.Cosmos/Sessions", "The replica store moves to Backlog.Modules.Sync.Api.Adapters — " + CosmosMove + "."),

        ("Backlog.Infrastructure.FileSystem/Calendar", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),
        ("Backlog.Infrastructure.FileSystem/DevPc", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),
        ("Backlog.Infrastructure.FileSystem/Events", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),
        ("Backlog.Infrastructure.FileSystem/Goals", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),
        ("Backlog.Infrastructure.FileSystem/Inbox", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),
        ("Backlog.Infrastructure.FileSystem/Insights", "The folder moves to its consumer's .Adapters/FileSystem — " + FileSystemFoldersMove + "."),

        ("Backlog.Infrastructure.Sqlite/Events", "The repository moves to Events' .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite/Goals", "The repository moves to Goals' .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite/Inbox", "The repository moves to the Inbox's .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite/Notifications", "The repository moves to Notifications' .Adapters/Sqlite — " + SqliteMove + "."),
        ("Backlog.Infrastructure.Sqlite/Sessions", "The repository moves to Sessions' .Adapters/Sqlite — " + SqliteMove + "."),
    ];

    /// <summary>No <c>.Adapters</c> project exists yet, so nothing is excepted.
    /// The first move creates one; it either keeps to §4 or adds a row here.</summary>
    internal static readonly (string Project, string Reference, string Reason)[] AdapterReferenceExceptions = [];

    /// <summary>No module references an adapter or a technology today, so nothing
    /// is excepted.</summary>
    internal static readonly (string Project, string Reference, string Reason)[] ModuleTechnologyExceptions = [];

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
            "An infrastructure project knows technology only (local ADR 0074 §1). Answer the port in the "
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
            + "under src/Modules (local ADR 0074 §1)");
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
            "A context's .Adapters project references its own module and .Abstractions, other modules' "
            + ".Abstractions and .Contracts.*, and technology projects — never another module's "
            + "implementation or .Adapters, and never a .UI (local ADR 0074 §4)");
    }

    [Fact]
    public void A_module_references_neither_its_adapters_nor_a_technology()
    {
        var modules = Repository.ProjectsUnder("src", "Modules").Where(IsModule).ToList();

        Assert.NotEmpty(modules);

        var missing = new List<string>();
        var found = modules
            .SelectMany(project => References(project, missing)
                .Where(IsAdaptersOrTechnology)
                .Select(reference => Edge(Name(project), reference)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        AssertBuilt(missing);
        AssertRatchet(
            found,
            ModuleTechnologyExceptions.Select(row => Edge(row.Project, row.Reference)),
            nameof(ModuleTechnologyExceptions),
            "A module declares ports; its .Adapters project answers them over a technology, and the module "
            + "sees neither (local ADR 0074 §4)");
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
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Work", true)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Work.Abstractions", true)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Goals.Abstractions", true)]
    [InlineData("Backlog.Modules.Brain.Adapters", "Backlog.Modules.Devbook.Contracts.Search", true)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Infrastructure.Sqlite", true)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.SharedKernel", true)]
    [InlineData("Backlog.Modules.Sync.Api.Adapters", "Backlog.Modules.Sync", true)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Goals", false)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Goals.Adapters", false)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.Modules.Work.UI", false)]
    [InlineData("Backlog.Modules.Brain.Adapters", "Backlog.Modules.Devbook.Contracts.UI", false)]
    [InlineData("Backlog.Modules.Work.Adapters", "Backlog.UI.Components", false)]
    public void An_adapters_reference_is_judged_by_section_4(string adapters, string reference, bool allowed)
    {
        Assert.Equal(allowed, AdapterReferenceViolation(adapters, reference) is null);
    }

    [Theory]
    [InlineData("Backlog.Infrastructure.Sqlite", true)]
    [InlineData("Backlog.Modules.Work.Adapters", true)]
    [InlineData("Backlog.Modules.Goals.Abstractions", false)]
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

    /// <summary>Every context name one infrastructure project carries, as the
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

    /// <summary>Why <paramref name="reference"/> breaks §4 for the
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
        var published = reference.Equals(module + ".Abstractions", StringComparison.Ordinal)
                     || reference.StartsWith(module + ".Contracts.", StringComparison.Ordinal);

        if (published) return null;
        if (context == own && reference.Equals(module, StringComparison.Ordinal)) return null;

        return context == own ? "its own context's adapters, host or other project" : "another module's implementation or adapters";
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

    /// <summary>A module and its published contract — not its screens, its host,
    /// or its adapters.</summary>
    private static bool IsModule(FileInfo project) =>
        !Repository.IsUserInterface(project)
        && !IsAdapters(project)
        && !project.Name.EndsWith(".Api.csproj", StringComparison.OrdinalIgnoreCase);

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
