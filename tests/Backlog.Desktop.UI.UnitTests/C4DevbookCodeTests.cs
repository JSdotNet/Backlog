using Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;
using Backlog.Modules.Devbook.Adapters.Roslyn;
using Backlog.Infrastructure.GitHub;
using Backlog.UI.Components.Diagrams.C4;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Code level of the C4 zoom tab over a fixture devbook in the 1.28.0 layout: a
/// workspace with a Devbook component, a building block that names its code folder in
/// <c>code</c>, a decision record about the component, and C# source in that folder.
/// <para>
/// This repository's own devbook has no building-block file yet, so its components
/// stop at level 3; the fixture is what proves level 4 end to end — catalog, reader,
/// mapping and the panel's zoom tab.
/// </para>
/// </summary>
public sealed class C4DevbookCodeTests : IDisposable
{
    private const string Devbook = "backlog.desktop.devbook";

    private const string Workspace = """
        workspace "Coded" "A workspace for the code tests" {
            !identifiers hierarchical
            model {
                backlog = softwareSystem "Prompt Backlog" "The system" {
                    desktop = container "Desktop App" "Windows client" ".NET MAUI" {
                        devbook = component "Devbook" "The devbook panels"
                        shell = component "Shell" "Holds the panes"
                    }
                }
                backlog.desktop.shell -> backlog.desktop.devbook "Offers the pane"
            }
            views {
                systemContext backlog "context-backlog" "Context" { include * }
                container backlog "containers-backlog" "Containers" { include * }
                component backlog.desktop "components-desktop" "Desktop App components" { include * }
            }
        }
        """;

    private const string BuildingBlock = """
        # Devbook

        ```meta
        c4: [backlog.desktop.devbook]
        code: [src/Devbook]
        ```

        The panels.
        """;

    private const string Decision = """
        # ADR 0004: Knowledge index is a generated database

        ```meta
        c4: [backlog.desktop.devbook]
        ```

        Prose.
        """;

    /// <summary>A debt record whose title names the Refresher type: the type's own
    /// debt.</summary>
    private const string RefresherDebt = """
        # TDR 0001: Refresher polls the folder instead of watching it

        ```meta
        c4: [backlog.desktop.devbook]
        severity: medium
        ```

        Prose.
        """;

    /// <summary>A debt record on the component that names none of its types.</summary>
    private const string PanelDebt = """
        # TDR 0002: The panels share one cache

        ```meta
        c4-touches: [backlog.desktop.devbook]
        severity: low
        ```

        Prose.
        """;

    private const string Refresher = """
        namespace Shop.Devbook;

        public sealed class Refresher : System.IDisposable
        {
            private readonly Builder _builder = new();

            public void Request(string root) { }

            public void Dispose() { }
        }
        """;

    private const string BuilderSource = """
        namespace Shop.Devbook;

        internal sealed class Builder
        {
            public bool Build(string root) => true;
        }
        """;

    private readonly List<TemporaryDirectory> _temps = [];

    /// <summary>The fixture repository: the devbook, and the source its building block
    /// names.</summary>
    private string CreateRepository(bool withBuildingBlock = true)
    {
        var temp = new TemporaryDirectory("backlog-c4-code");
        _temps.Add(temp);
        var root = temp.Path;

        var arc42 = Path.Combine(root, ".devbook", "arc42");
        Write(Path.Combine(arc42, C4DevbookStore.WorkspaceFile), Workspace);
        Write(Path.Combine(arc42, "adr", "0004-knowledge-index.md"), Decision);
        Write(Path.Combine(arc42, "tdr", "0001-refresher-polls.md"), RefresherDebt);
        Write(Path.Combine(arc42, "tdr", "0002-one-cache.md"), PanelDebt);
        if (withBuildingBlock) Write(Path.Combine(arc42, "building-blocks", "devbook.md"), BuildingBlock);
        Directory.CreateDirectory(Path.Combine(root, ".devbook", "domain"));

        Write(Path.Combine(root, "src", "Devbook", "Refresher.cs"), Refresher);
        Write(Path.Combine(root, "src", "Devbook", "Builder.cs"), BuilderSource);
        return root;

        static void Write(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content.Replace("\r\n", "\n", StringComparison.Ordinal));
        }
    }

    private (AppFeatureSettingsStore Features, GitHubSettingsStore GitHub, DevbookFolderSource Folders, WorkspaceSettingsStore Workspace, string Alias) Sources(string clone)
    {
        var scratchTemp = new TemporaryDirectory("backlog-c4-code-settings");
        _temps.Add(scratchTemp);
        var scratch = scratchTemp.Path;

        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(scratch, "features", "features.json"));

        var gitHub = new GitHubSettingsStore(Path.Combine(scratch, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with { CloneDirectory = clone };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var workspace = new WorkspaceSettingsStore(Path.Combine(scratch, "store"));
        return (features, gitHub, new DevbookFolderSource(gitHub, workspace), workspace, repository.Alias);
    }

    private async Task<C4Catalog> LoadAsync(string clone)
    {
        var (features, _, folders, _, alias) = Sources(clone);
        using var store = new C4DevbookStore(folders);
        return await store.LoadAsync(alias);
    }

    // ---- the catalog and the reader ----------------------------------------------------

    [Fact]
    public async Task A_component_whose_building_block_names_code_has_a_code_level()
    {
        var clone = CreateRepository();
        var catalog = await LoadAsync(clone);
        var code = new C4DevbookCode(new CSharpCodeReader(), new RecordingLauncher()).For(catalog);

        Assert.Equal(Path.GetFullPath(clone), Path.GetFullPath(catalog.RepositoryRoot!));
        Assert.True(code.Has(Devbook));
        Assert.False(code.Has("backlog.desktop.shell"));
        Assert.False(code.Has("backlog.desktop"));
    }

    [Fact]
    public async Task Without_a_building_block_no_component_has_a_code_level()
    {
        var catalog = await LoadAsync(CreateRepository(withBuildingBlock: false));
        var code = new C4DevbookCode(new CSharpCodeReader(), new RecordingLauncher()).For(catalog);

        Assert.False(code.Has(Devbook));
    }

    [Fact]
    public async Task The_level_is_the_folders_types_with_their_members_uses_and_the_components_decisions()
    {
        var catalog = await LoadAsync(CreateRepository());
        var code = new C4DevbookCode(new CSharpCodeReader(), new RecordingLauncher()).For(catalog);

        var level = await code.Load(Devbook, TestContext.Current.CancellationToken);

        Assert.Null(level.Problem);
        Assert.Equal("Devbook", level.Component);
        Assert.Equal(["src/Devbook"], level.Folders);

        var refresher = level.Types.Single(type => type.Name == "Refresher");
        Assert.Equal("«sealed class» : System.IDisposable", refresher.Stereotype);
        Assert.Equal(["src/Devbook/Refresher.cs"], refresher.FilePaths);
        Assert.Contains("+ Request(string root) : void", refresher.PublicMembers);
        Assert.DoesNotContain(refresher.PublicMembers, member => member.Contains("_builder", StringComparison.Ordinal));
        Assert.Contains(refresher.AllMembers, member => member.StartsWith("- _builder", StringComparison.Ordinal));

        Assert.Equal("«internal sealed class»", level.Types.Single(type => type.Name == "Builder").Stereotype);
        Assert.Contains(new C4CodeUse(refresher.Id, "Shop.Devbook.Builder", C4CodeUseKind.Holds), level.Uses);

        var decision = Assert.Single(level.Decisions);
        Assert.Equal("0004", decision.Number);
        Assert.Equal("Knowledge index is a generated database", decision.Title);
        Assert.EndsWith("adr/0004-knowledge-index.md", decision.Path, StringComparison.Ordinal);
    }

    /// <summary>
    /// The type panel's Technical debt: the component's debt records, and per type the
    /// ones whose title names it — a chapter and its code are paired through naming,
    /// never a path (devbook-chapter-metadata.md).
    /// </summary>
    [Fact]
    public async Task The_components_debt_is_on_the_level_and_a_type_carries_the_debt_that_names_it()
    {
        var catalog = await LoadAsync(CreateRepository());
        var code = new C4DevbookCode(new CSharpCodeReader(), new RecordingLauncher()).For(catalog);

        var level = await code.Load(Devbook, TestContext.Current.CancellationToken);

        Assert.Equal(["0001", "0002"], level.Debt.Select(record => record.Number).Order(StringComparer.Ordinal));
        Assert.Contains(level.Debt, record => record.Title == "Refresher polls the folder instead of watching it");

        var refresher = level.Types.Single(type => type.Name == "Refresher");
        var debt = Assert.Single(refresher.Debt);
        Assert.Equal("0001", debt.Number);
        Assert.EndsWith("tdr/0001-refresher-polls.md", debt.Path, StringComparison.Ordinal);

        Assert.Empty(level.Types.Single(type => type.Name == "Builder").Debt);

        // A debt record is no decision.
        Assert.Equal(["0004"], level.Decisions.Select(record => record.Number));
    }

    /// <summary>A type is named as a word, its type parameters aside: "Builder" is not
    /// named by "Builders" or "DevbookBuilder", and "Cache&lt;T&gt;" is by "Cache".</summary>
    [Fact]
    public void A_record_names_a_type_by_its_name_as_a_whole_word()
    {
        Assert.True(C4DevbookCode.Names("Refresher polls the folder", "Refresher"));
        Assert.True(C4DevbookCode.Names("The Cache leaks", "Cache<T>"));
        Assert.False(C4DevbookCode.Names("Builders are slow", "Builder"));
        Assert.False(C4DevbookCode.Names("DevbookBuilder is slow", "Builder"));
        Assert.False(C4DevbookCode.Names("anything", ""));
    }

    /// <summary>Scenario "The source changed": a type added since the last opening is
    /// in the next one.</summary>
    [Fact]
    public async Task Opening_the_level_again_reads_the_source_as_it_is_now()
    {
        var clone = CreateRepository();
        var catalog = await LoadAsync(clone);
        var code = new C4DevbookCode(new CSharpCodeReader(), new RecordingLauncher()).For(catalog);
        Assert.Equal(2, (await code.Load(Devbook, TestContext.Current.CancellationToken)).Types.Count);

        File.WriteAllText(Path.Combine(clone, "src", "Devbook", "Added.cs"), "namespace Shop.Devbook; public record Added(int Value);");

        Assert.Contains((await code.Load(Devbook, TestContext.Current.CancellationToken)).Types, type => type.Name == "Added");
    }

    [Fact]
    public async Task Open_in_editor_hands_the_launcher_the_files_full_path_and_reports_its_failure()
    {
        var clone = CreateRepository();
        var launcher = new RecordingLauncher();
        var code = new C4DevbookCode(new CSharpCodeReader(), launcher).For(await LoadAsync(clone));

        Assert.Null(await code.OpenInEditor!("src/Devbook/Refresher.cs"));
        Assert.Equal([Path.Combine(Path.GetFullPath(clone), "src", "Devbook", "Refresher.cs")], launcher.Opened);

        Assert.Contains("not inside the repository", await code.OpenInEditor("../elsewhere.cs"), StringComparison.Ordinal);

        launcher.Failure = "VS Code is not installed.";
        Assert.Equal("VS Code is not installed.", await code.OpenInEditor("src/Devbook/Builder.cs"));
    }

    // ---- files changed outside the app -------------------------------------------------

    /// <summary>One store, kept across loads the way the app's singleton is, so a
    /// second load is asked of the catalog the first one cached.</summary>
    private C4DevbookStore Store(string clone, out string alias)
    {
        var (features, _, folders, _, repositoryAlias) = Sources(clone);
        alias = repositoryAlias;
        var store = new C4DevbookStore(folders);
        _stores.Add(store);
        return store;
    }

    private readonly List<C4DevbookStore> _stores = [];

    private static string BuildingBlockPath(string clone) =>
        Path.Combine(clone, ".devbook", "arc42", "building-blocks", "devbook.md");

    [Fact]
    public async Task An_unchanged_folder_is_served_from_the_cached_catalog()
    {
        var store = Store(CreateRepository(), out var alias);

        var first = await store.LoadAsync(alias);

        Assert.Same(first, await store.LoadAsync(alias));
    }

    /// <summary>A building block a <c>git pull</c> or an editor adds is read on the next
    /// load, with no feature switch toggled, and its <c>code</c> makes the Code level
    /// reachable.</summary>
    [Fact]
    public async Task A_building_block_added_outside_the_app_is_read_on_the_next_load()
    {
        var clone = CreateRepository(withBuildingBlock: false);
        var store = Store(clone, out var alias);
        Assert.Empty((await store.LoadAsync(alias)).CodeOf(Devbook));

        Directory.CreateDirectory(Path.GetDirectoryName(BuildingBlockPath(clone))!);
        File.WriteAllText(BuildingBlockPath(clone), BuildingBlock);

        Assert.Equal(["src/Devbook"], (await store.LoadAsync(alias)).CodeOf(Devbook));
    }

    /// <summary>A building block changed outside the app is read again — over the
    /// workspace already parsed, since no <c>.dsl</c> moved, so the explorers keep their
    /// layout.</summary>
    [Fact]
    public async Task A_building_block_changed_outside_the_app_is_read_on_the_next_load()
    {
        var clone = CreateRepository();
        var store = Store(clone, out var alias);
        var before = await store.LoadAsync(alias);
        Assert.NotEmpty(before.CodeOf(Devbook));

        File.WriteAllText(BuildingBlockPath(clone), BuildingBlock.Replace("code: [src/Devbook]", "code: [src/Devbook, src/Shared]", StringComparison.Ordinal));

        var after = await store.LoadAsync(alias);
        Assert.Equal(["src/Devbook", "src/Shared"], after.CodeOf(Devbook));
        Assert.Same(before.Workspaces[0].Workspace, after.Workspaces[0].Workspace);
    }

    [Fact]
    public async Task A_building_block_deleted_outside_the_app_is_gone_on_the_next_load()
    {
        var clone = CreateRepository();
        var store = Store(clone, out var alias);
        Assert.NotEmpty((await store.LoadAsync(alias)).CodeOf(Devbook));

        File.Delete(BuildingBlockPath(clone));

        Assert.Empty((await store.LoadAsync(alias)).CodeOf(Devbook));
    }

    /// <summary>A workspace changed outside the app is parsed again, not relinked over
    /// the model it replaced.</summary>
    [Fact]
    public async Task A_workspace_changed_outside_the_app_is_parsed_again_on_the_next_load()
    {
        var clone = CreateRepository();
        var store = Store(clone, out var alias);
        var before = await store.LoadAsync(alias);

        File.WriteAllText(
            Path.Combine(clone, ".devbook", "arc42", C4DevbookStore.WorkspaceFile),
            Workspace.Replace("shell = component \"Shell\" \"Holds the panes\"", "shell = component \"Shell\" \"Holds the panes\"\n                        tray = component \"Tray\" \"The tray\"", StringComparison.Ordinal));

        var after = await store.LoadAsync(alias);
        Assert.NotSame(before.Workspaces[0].Workspace, after.Workspaces[0].Workspace);
        Assert.NotNull(after.Workspaces[0].Workspace.Element("backlog.desktop.tray"));
    }

    // ---- what the panel shows ---------------------------------------------------------

    /// <summary>
    /// End to end through the architecture panel: zooming into Devbook on the zoom tab
    /// opens its Code level read from the fixture's source, its decision opens the
    /// record's chapter, and Open in editor reaches the host's launcher.
    /// </summary>
    [Fact]
    public async Task The_surface_opens_the_code_level_of_a_component_with_code()
    {
        var clone = CreateRepository();
        var (features, gitHub, folders, workspace, alias) = Sources(clone);
        var launcher = new RecordingLauncher();
        var asked = new List<DevbookChapterLink>();

        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogC4Zoom.attach", _ => true).SetResult(true);
        context.Services.AddSingleton(workspace);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<C4DevbookStore>();
        context.Services.AddSingleton<IFolderEditorLauncher>(launcher);
        context.Services.AddSingleton<CSharpCodeReader>();
        context.Services.AddSingleton<C4DevbookCode>();

        var panel = context.Render<Arc42DevbookPanel>(parameters => parameters
            .Add(component => component.RepositoryAlias, alias)
            .Add(component => component.SelectedPath, (string?)null)
            .Add(component => component.OnNavigateToChapter, EventCallback.Factory.Create<DevbookChapterLink>(this, asked.Add)));
        panel.WaitForAssertion(() => Assert.Empty(panel.FindAll("[data-testid='arc42-loading']")));

        // The surface lists the component's Code level among its views.
        Assert.Contains(panel.FindAll("[data-testid='arc42-surface-view']"), line => line.GetAttribute("data-code") == Devbook);

        var explorer = panel.FindComponent<C4ZoomExplorer>();
        await explorer.InvokeAsync(() => explorer.Instance.ZoomIn(C4MermaidWriter.AliasOf("backlog"), "context-backlog"));
        await explorer.InvokeAsync(() => explorer.Instance.ZoomIn(C4MermaidWriter.AliasOf("backlog.desktop"), "containers-backlog"));
        await explorer.InvokeAsync(() => explorer.Instance.ZoomIn(C4MermaidWriter.AliasOf(Devbook), "components-desktop"));

        // The fixture marks no domain model: the Application lens, whose Public detail
        // leaves the internal Builder out until All is chosen.
        panel.WaitForAssertion(() => Assert.Single(panel.FindAll("[data-testid='c4-code-type']")), TimeSpan.FromSeconds(10));
        panel.Find("[data-testid='c4-code-detail-all']").Click();
        panel.WaitForAssertion(() => Assert.Equal(2, panel.FindAll("[data-testid='c4-code-type']").Count), TimeSpan.FromSeconds(10));

        Assert.Contains("Code — Devbook component", panel.Find("[data-testid='c4-code-title']").TextContent, StringComparison.Ordinal);
        Assert.Contains("src/Devbook", panel.Find("[data-testid='c4-code-source']").TextContent, StringComparison.Ordinal);

        await panel.Find("[data-testid='c4-code-open']").ClickAsync(new());
        Assert.Single(launcher.Opened);

        await panel.Find("[data-testid='c4-code-decision']").ClickAsync(new());
        Assert.Contains(asked, link => link.Path.EndsWith("adr/0004-knowledge-index.md", StringComparison.Ordinal));
    }

    /// <summary>The words a class box and the type panel print: the kind with its
    /// modifiers, UML's visibility marks, and a record's number apart from its title.</summary>
    [Fact]
    public void Mapping_reads_kinds_marks_and_record_numbers_the_way_the_panel_prints_them()
    {
        Assert.Equal("~ Build() : bool", C4DevbookCode.Line(new CodeMember("Build", CodeMemberKind.Method, CodeAccessibility.Internal, [], "Build() : bool", "a.cs")));
        Assert.Equal("# Run() : void", C4DevbookCode.Line(new CodeMember("Run", CodeMemberKind.Method, CodeAccessibility.Protected, [], "Run() : void", "a.cs")));
        Assert.Equal("- _x : int", C4DevbookCode.Line(new CodeMember("_x", CodeMemberKind.Field, CodeAccessibility.Private, [], "_x : int", "a.cs")));

        var type = new CodeType("N.Shape", "Shape", "N", null, CodeTypeKind.RecordStruct, CodeAccessibility.Public, ["public", "readonly"], ["IShape", "IEquatable<Shape>"], ["a.cs"], []);
        Assert.Equal("readonly record struct", C4DevbookCode.KindOf(type));
        Assert.Equal("«readonly record struct» : IShape, IEquatable<Shape>", C4DevbookCode.Stereotype(type));

        var nested = type with { Kind = CodeTypeKind.Class, Accessibility = CodeAccessibility.PrivateProtected, Modifiers = ["private", "protected", "static"], BaseList = [] };
        Assert.Equal("«private protected static class»", C4DevbookCode.Stereotype(nested));

        var record = C4DevbookCode.Record(new C4LinkedRecord(".devbook/arc42/adr/0015-store.md", "ADR 0015: The devbook database lives in app storage", C4RecordKind.Decision, null, null, []));
        Assert.Equal(("0015", "The devbook database lives in app storage"), (record.Number, record.Title));

        var debt = C4DevbookCode.Record(new C4LinkedRecord(".devbook/arc42/tdr/0001-polls.md", "TDR 0001: Refresher polls", C4RecordKind.Debt, null, null, []));
        Assert.Equal(("0001", "Refresher polls"), (debt.Number, debt.Title));

        var untitled = C4DevbookCode.Record(new C4LinkedRecord("notes/decision.md", "Use SQLite", C4RecordKind.Decision, null, null, []));
        Assert.Equal((string.Empty, "Use SQLite"), (untitled.Number, untitled.Title));
    }

    /// <summary>What the lenses read off a type: its namespace, whether it is public,
    /// nested or an enum, and the part its base list names it for.</summary>
    [Fact]
    public void Mapping_carries_the_facts_the_lenses_group_types_by()
    {
        var order = new CodeType("Shop.Orders.Order", "Order", "Shop.Orders", null, CodeTypeKind.Class, CodeAccessibility.Public, ["public"], ["AggregateRoot<OrderId>"], ["a.cs"], []);
        var line = order with { Id = "Shop.Orders.Order.Line", Name = "Line", ContainingType = "Shop.Orders.Order", Accessibility = CodeAccessibility.Private, BaseList = [] };
        var status = order with { Id = "Shop.Orders.Status", Name = "Status", Kind = CodeTypeKind.Enum, Accessibility = CodeAccessibility.Internal, BaseList = [] };

        var mapped = C4DevbookCode.Map(order);
        Assert.Equal(("Shop.Orders", true, false, false, C4CodeRole.Root), (mapped.Namespace, mapped.IsPublic, mapped.IsNested, mapped.IsEnum, mapped.Role));

        var nested = C4DevbookCode.Map(line);
        Assert.Equal((false, true, C4CodeRole.None), (nested.IsPublic, nested.IsNested, nested.Role));

        var @enum = C4DevbookCode.Map(status);
        Assert.Equal((false, true), (@enum.IsPublic, @enum.IsEnum));
    }

    /// <summary>A marker is matched by its name alone: type arguments, a namespace and
    /// <c>global::</c> taken off, and the root wins over the others.
    /// <c>IValueObject</c> and <c>ValueObject</c> name no part.</summary>
    [Theory]
    [InlineData(C4CodeRole.Root, "IAggregateRoot")]
    [InlineData(C4CodeRole.Root, "AggregateRoot<OrderId>")]
    [InlineData(C4CodeRole.Root, "global::Shop.Kernel.AggregateRoot<Guid>")]
    [InlineData(C4CodeRole.Root, "Entity<OrderId>", "IAggregateRoot")]
    [InlineData(C4CodeRole.Root, "ImmutableAggregateRoot<Goal, GoalId>")]
    [InlineData(C4CodeRole.Root, "JSdotNet.Domain.Entities.ImmutableAggregateRoot<Goal, Guid>")]
    [InlineData(C4CodeRole.Entity, "IEntity")]
    [InlineData(C4CodeRole.Entity, "IEntity<string>")]
    [InlineData(C4CodeRole.Entity, "Shop.Kernel.Entity<Guid>")]
    [InlineData(C4CodeRole.None, "IValueObject")]
    [InlineData(C4CodeRole.None, "ValueObject")]
    [InlineData(C4CodeRole.Entity, "IValueObject", "IEntity")]
    [InlineData(C4CodeRole.None, "IEquatable<Money>")]
    [InlineData(C4CodeRole.None, "AggregateRootFactory")]
    [InlineData(C4CodeRole.None)]
    public void The_role_is_read_off_the_base_list(C4CodeRole expected, params string[] baseList) =>
        Assert.Equal(expected, C4DevbookCode.RoleOf(baseList));

    /// <summary>A value object carries no marker (local ADR 0079 §11): a record or record
    /// struct with a static <c>Create</c> that returns <c>Result&lt;T&gt;</c> of itself is read as one,
    /// and a marker in the base list still wins over the convention.</summary>
    [Theory]
    [InlineData(C4CodeRole.ValueObject, CodeTypeKind.Record, "Create(string text) : Result<EventDate>")]
    [InlineData(C4CodeRole.ValueObject, CodeTypeKind.RecordStruct, "Create(DateOnly value) : JSdotNet.Results.Result<Shop.EventDate>")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Record, "Create(string text) : Result<Order>")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Class, "Create(string text) : Result<EventDate>")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Record, "Create(string text) : EventDate")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Record, "Create(string text) : Result")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Record, "Parse(string text) : Result<EventDate>")]
    [InlineData(C4CodeRole.None, CodeTypeKind.Record)]
    public void A_record_with_a_Result_factory_is_a_value_object(C4CodeRole expected, CodeTypeKind kind, string? factory = null)
    {
        CodeMember[] members = factory is null
            ? []
            : [new CodeMember(factory[..factory.IndexOf('(', StringComparison.Ordinal)], CodeMemberKind.Method, CodeAccessibility.Public, ["public", "static"], factory, "a.cs")];
        var type = new CodeType("Shop.EventDate", "EventDate", "Shop", null, kind, CodeAccessibility.Public, ["public", "sealed"], [], ["a.cs"], members);

        Assert.Equal(expected, C4DevbookCode.RoleOf(type));
    }

    /// <summary>An instance <c>Create</c> is no factory, and a marker beats the convention.</summary>
    [Fact]
    public void Only_a_static_factory_makes_a_value_object_and_a_marker_wins()
    {
        var factory = new CodeMember("Create", CodeMemberKind.Method, CodeAccessibility.Public, ["public", "static"], "Create(string text) : Result<Goal>", "a.cs");
        var root = new CodeType("Shop.Goal", "Goal", "Shop", null, CodeTypeKind.Record, CodeAccessibility.Public, ["public", "sealed"], ["ImmutableAggregateRoot<Goal, GoalId>"], ["a.cs"], [factory]);
        Assert.Equal(C4CodeRole.Root, C4DevbookCode.RoleOf(root));
        Assert.Equal(C4CodeRole.Root, C4DevbookCode.Map(root).Role);

        var instance = root with { BaseList = [], Members = [factory with { Modifiers = ["public"] }] };
        Assert.Equal(C4CodeRole.None, C4DevbookCode.RoleOf(instance));
    }

    /// <summary>The reader's three kinds of use reach the picture as they are.</summary>
    [Fact]
    public void Mapping_keeps_the_kind_of_each_use()
    {
        var model = new CodeModel("src", [],
        [
            new CodeTypeUse("A", "B", CodeUseKind.Inherits),
            new CodeTypeUse("A", "C", CodeUseKind.Holds),
            new CodeTypeUse("A", "D", CodeUseKind.References),
        ]);

        var level = C4DevbookCode.Map("Shop", ["src"], [model], []);

        Assert.Equal([C4CodeUseKind.Inherits, C4CodeUseKind.Holds, C4CodeUseKind.References], level.Uses.Select(use => use.Kind));
    }

    private sealed class RecordingLauncher : IFolderEditorLauncher
    {
        public List<string> Opened { get; } = [];

        public string? Failure { get; set; }

        public Task OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task OpenFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            if (Failure is not null) throw new FolderEditorLaunchException(Failure);

            Opened.Add(filePath);
            return Task.CompletedTask;
        }
    }

    public void Dispose()
    {
        foreach (var store in _stores) store.Dispose();

        foreach (var temp in _temps) temp.Dispose();
    }
}
