using Backlog.Desktop.UI.Devbook;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The sync selector, from the panes' side, now that a direction is Backlog's and
/// not the chapter's (devbook's branch-true decision): a pick lands in the
/// repository's direction map by the block's address and no file changes, so it
/// is offered on a read-only branch snapshot too — and refused on an archived
/// repository (local ADR 0102 §2), which shows the direction and offers nothing.
/// Another writer — a tool call over MCP — moving the map redraws the pane. The
/// Domain view offers it in its As written mode, which shows the file itself.
/// </summary>
public sealed class DevbookSyncWriteTests : IDisposable
{
    private const string Alias = "backlog";
    private const string ContextFile = "domain/orders/context.md";
    private const string Picker = ".file-view__header .sync-select__value";

    private readonly List<TemporaryDirectory> _temps = [];
    private readonly List<BunitContext> _contexts = [];

    [Theory]
    [InlineData(DevbookSourceKind.LocalFolder)]
    [InlineData(DevbookSourceKind.Branch)]
    public async Task A_pick_in_the_domain_view_as_written_states_the_direction_in_the_map_and_writes_no_file(DevbookSourceKind source)
    {
        using var harness = DomainHarness(source, out var directions, out var file);
        var before = File.ReadAllBytes(file);

        var component = Render(harness);
        component.WaitForAssertion(() => Assert.Single(component.FindAll(Picker)));

        // Left on the picker states pull.
        await KeyDownAsync(component, "ArrowLeft");

        component.WaitForAssertion(() =>
        {
            var statement = Assert.Single(directions.List(Alias));
            Assert.Equal(new DevbookSyncStatement(ContextFile, "pull", DevbookLocalAuthor.Name, statement.At), statement);
        });
        component.WaitForAssertion(() => Assert.Contains("badge--sync-pull", component.Find(Picker).ClassName, StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Inheriting_again_clears_the_entry()
    {
        using var harness = DomainHarness(DevbookSourceKind.LocalFolder, out var directions, out _);
        directions.Set(Alias, ContextFile, "push", "someone");

        var component = Render(harness);
        component.WaitForAssertion(() => Assert.Contains("badge--sync-push", component.Find(Picker).ClassName, StringComparison.Ordinal));

        // Down on the picker states nothing, so the block inherits.
        await KeyDownAsync(component, "ArrowDown");

        component.WaitForAssertion(() => Assert.Empty(directions.List(Alias)));
    }

    [Fact]
    public void An_archived_repository_shows_the_direction_and_offers_no_pick()
    {
        using var harness = DomainHarness(DevbookSourceKind.LocalFolder, out var directions, out _, archived: true);
        directions.Set(Alias, ContextFile, "push", "someone");

        var component = Render(harness);

        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".file-view__header [data-testid='devbook-sync']")));
        Assert.Empty(component.FindAll(Picker));
        Assert.Contains("push", component.Find(".file-view__header [data-testid='devbook-sync']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_writer_moving_the_map_redraws_the_open_chapter()
    {
        using var harness = DomainHarness(DevbookSourceKind.LocalFolder, out var directions, out _);

        var component = Render(harness);
        component.WaitForAssertion(() => Assert.Contains("badge--sync-report", component.Find(Picker).ClassName, StringComparison.Ordinal));

        // What a tool call over MCP, or another pane, does: write the store directly.
        directions.Set(Alias, ".devbook/domain/orders/context.md", "off", "someone");

        component.WaitForAssertion(() => Assert.Contains("badge--sync-off", component.Find(Picker).ClassName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pick_in_the_design_view_states_the_direction_in_the_map_on_a_branch_and_writes_no_file()
    {
        var root = TempDir();
        var design = Path.Combine(root, ".design");
        Directory.CreateDirectory(design);
        var file = Path.Combine(design, "component-libraries.md");
        File.WriteAllText(file, "# Component Libraries\n\n```meta\nstatus: draft\n```\n\nThe libraries.\n");
        var before = File.ReadAllBytes(file);

        var (context, _) = Context(root, DevbookSourceKind.Branch);
        var directions = new SessionDevbookSubjectStateStore();
        context.Services.AddSingleton<IDevbookSyncDirectionStore>(directions);
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        using var harness = new Harness(context);

        var component = context.Render<DesignDevbookView>(parameters => parameters
            .Add(view => view.RepositoryAlias, Alias)
            .Add(view => view.SelectedPath, "component-libraries.md"));
        component.WaitForAssertion(() => Assert.Single(component.FindAll(Picker)));

        // Right on the picker states push.
        await KeyDownAsync(component, "ArrowRight");

        component.WaitForAssertion(() => Assert.Equal("push", directions.Get(Alias, "design/component-libraries.md")));
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>A direction is set per file on screen: the scope offers a picker on
    /// the file's own block — the title, however it is reported — and describes a
    /// chapter only when the map gives it a direction of its own, read-only.</summary>
    [Fact]
    public void The_scope_offers_the_files_own_block_and_shows_a_chapters_own_direction_read_only()
    {
        var root = TempDir();
        var domain = Path.Combine(root, ".domain", "orders");
        Directory.CreateDirectory(domain);
        File.WriteAllText(Path.Combine(domain, "domain.md"), OrdersPage);

        var inheriting = DevbookSyncReading.Read(Path.Combine(root, ".domain"), DevbookFolder.Domain, "orders/domain.md", _ => null);
        var scope = inheriting.Scope("orders/domain.md", (_, _) => Task.CompletedTask);

        Assert.NotNull(inheriting.Describe(DevbookMetadataLevel.Chapter, "Order"));
        Assert.Null(scope.Describe(DevbookMetadataLevel.Chapter, "Order"));
        Assert.NotNull(scope.Describe(DevbookMetadataLevel.File, null));
        Assert.NotNull(scope.Describe(DevbookMetadataLevel.Chapter, "Orders"));
        Assert.True(scope.CanChange);
        Assert.True(scope.CanChangeAt(DevbookMetadataLevel.File, null));
        Assert.True(scope.CanChangeAt(DevbookMetadataLevel.Chapter, "Orders"));
        Assert.False(scope.CanChangeAt(DevbookMetadataLevel.Chapter, "Order"));

        var stating = DevbookSyncReading.Read(
            Path.Combine(root, ".domain"),
            DevbookFolder.Domain,
            "orders/domain.md",
            address => address == OrderAddress ? "pull" : null);
        var chapter = stating.Scope("orders/domain.md", (_, _) => Task.CompletedTask).Describe(DevbookMetadataLevel.Chapter, "Order");
        Assert.NotNull(chapter);
        Assert.Equal("pull", chapter.Stated);
        Assert.False(stating.Scope("orders/domain.md", (_, _) => Task.CompletedTask).CanChangeAt(DevbookMetadataLevel.Chapter, "Order"));

        // A pane that cannot write offers nothing anywhere.
        Assert.False(stating.Scope("orders/domain.md", null).CanChangeAt(DevbookMetadataLevel.File, null));
    }

    /// <summary>The page's header carries the one picker; the unit chapter on the
    /// page draws none, and the word a chapter states by hand stays a badge.</summary>
    [Fact]
    public void A_unit_chapter_in_the_domain_view_as_written_gets_no_picker()
    {
        var component = RenderOrders(OrdersPage, _ => { });

        component.WaitForAssertion(() => Assert.Single(component.FindAll(Picker)));
        var picker = Assert.Single(component.FindAll(".sync-select"));
        Assert.NotNull(picker.Closest(".file-view__header"));
        var chapterBadge = Assert.Single(component.FindAll("[data-testid='devbook-sync']"), badge => badge.Closest(".file-view__header") is null);
        Assert.Equal("sync off", chapterBadge.TextContent);
    }

    /// <summary>A chapter the map gives a direction of its own — from an earlier
    /// picker, the MCP server, an import — still shows it, read-only, while the
    /// header keeps the one picker.</summary>
    [Fact]
    public void A_unit_chapter_with_its_own_direction_in_the_map_shows_it_read_only()
    {
        var component = RenderOrders(OrdersPageUnstated, directions => directions.Set(Alias, OrderAddress, "pull", "someone"));

        component.WaitForAssertion(() =>
        {
            var chapterBadge = Assert.Single(component.FindAll(".badge--sync"), badge => badge.Closest(".file-view__header") is null);
            Assert.Equal("sync pull", chapterBadge.TextContent);
            Assert.Equal("SPAN", chapterBadge.TagName);
            Assert.Contains("badge--sync-pull", chapterBadge.ClassList);
        });
        var picker = Assert.Single(component.FindAll(".sync-select"));
        Assert.NotNull(picker.Closest(".file-view__header"));
        Assert.Single(component.FindAll(Picker));
    }

    private const string OrderAddress = "domain/orders/domain.md#order";

    private const string OrdersPage = "# Orders\n\n```meta\ntype: domain\n```\n\n## Order\n\n```meta\ntype: aggregate\nsync: off\n```\n\nOrder text.\n";

    private const string OrdersPageUnstated = "# Orders\n\n```meta\ntype: domain\n```\n\n## Order\n\n```meta\ntype: aggregate\n```\n\nOrder text.\n";

    /// <summary>The domain view as written on <c>orders/domain.md</c>, holding
    /// <paramref name="page"/>, over a direction map <paramref name="seed"/> fills
    /// first; waits for the chapter's text.</summary>
    private IRenderedComponent<DomainViewAsWritten> RenderOrders(string page, Action<IDevbookSyncDirectionStore> seed)
    {
        var root = TempDir();
        var orders = Path.Combine(root, ".domain", "orders");
        Directory.CreateDirectory(orders);
        File.WriteAllText(Path.Combine(orders, "domain.md"), page);
        File.WriteAllText(Path.Combine(orders, "context.md"), "# Orders\n\n```meta\ntype: context\nindex: root\n```\n\nThe orders.\n");

        var (context, folders) = Context(root, DevbookSourceKind.LocalFolder);
        _contexts.Add(context);
        var directions = new SessionDevbookSubjectStateStore();
        seed(directions);
        context.Services.AddSingleton<IDevbookSyncDirectionStore>(directions);
        context.Services.AddSingleton<IAppFeatureSettings>(
            new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json")));
        context.Services.AddSingleton(new DomainDevbookStore(folders));
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        var component = context.Render<DomainViewAsWritten>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, Alias)
            .Add(panel => panel.SelectedPath, "orders/domain.md"));
        component.WaitForAssertion(() => Assert.Contains("Order text.", component.Markup, StringComparison.Ordinal));
        return component;
    }

    // --- Fixtures --------------------------------------------------------------

    /// <summary>An arrow on the header's sync picker, found and dispatched in one
    /// turn of the renderer, as the pane keeps landing renders.</summary>
    private static Task KeyDownAsync<TComponent>(IRenderedComponent<TComponent> component, string key)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        component.InvokeAsync(() => component.Find(Picker).KeyDownAsync(new KeyboardEventArgs { Key = key }));

    private static IRenderedComponent<DomainViewAsWritten> Render(Harness harness) =>
        harness.Context.Render<DomainViewAsWritten>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, Alias)
            .Add(panel => panel.SelectedPath, "orders/context.md"));

    /// <summary>A domain folder holding one context, whose context.md's own block is
    /// the context's sync level — domain/'s widest since devbook contract 39 removed
    /// context-map.md — with a session direction map the panel finds.</summary>
    private Harness DomainHarness(DevbookSourceKind source, out IDevbookSyncDirectionStore directions, out string file, bool archived = false)
    {
        var root = TempDir();
        var orders = Path.Combine(root, ".domain", "orders");
        Directory.CreateDirectory(orders);
        file = Path.Combine(orders, "context.md");
        File.WriteAllText(file, "# Orders\n\n```meta\ntype: context\nindex: root\n```\n\nOriginal prose.\n");

        var (context, folders) = Context(root, source);
        folders.Archived = archived;

        var store = new SessionDevbookSubjectStateStore();
        directions = store;
        context.Services.AddSingleton<IDevbookSyncDirectionStore>(store);
        context.Services.AddSingleton<IAppFeatureSettings>(
            new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json")));
        context.Services.AddSingleton(new DomainDevbookStore(folders));
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context);
    }

    /// <summary>The services every pane here asks for, over one root resolved as
    /// the clone or as a branch snapshot.</summary>
    private static (BunitContext Context, StubFolderSource Folders) Context(string root, DevbookSourceKind source)
    {
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var branch = source is DevbookSourceKind.Branch;
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = branch ? null : root,
            UseLocalDevbookFolder = !branch,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var folders = new StubFolderSource(root, source);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new WorkspaceSettingsStore(Path.Combine(root, "store")));
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<DevbookChapterWriter>();

        return (context, folders);
    }

    private string TempDir()
    {
        var temp = new TemporaryDirectory("devbook-sync-write-tests");
        _temps.Add(temp);
        return temp.Path;
    }

    public void Dispose()
    {
        foreach (var context in _contexts)
        {
            context.Dispose();
        }

        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    private sealed record Harness(BunitContext Context) : IDisposable
    {
        public void Dispose() => Context.Dispose();
    }
}
