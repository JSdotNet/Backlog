using AngleSharp.Dom;

using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's cards carrying the remarks of their chapters, proved through the
/// host: <see cref="DomainView"/> on a context's Features page and an aggregate's Always
/// true tab, over a session remark store, with As written beside it on the same store.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
public sealed class DomainViewCardRemarksTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string Alias = "backlog";
    private const string FeaturesPath = ".domain/tasks/features.md";
    private const string Branch = "feature/remark-kinds";

    private const string Features = """
        # Features

        ```meta
        type: features
        status: draft
        ```

        ## Capture

        ```meta
        type: feature
        status: draft
        ```

        Write a task down.

        One line, then Enter.

        ## Steps

        ```meta
        type: feature
        status: draft
        ```

        Break a task into steps.
        """;

    private const string ContextPath = ".domain/tasks/context.md";

    /// <summary>One chapter with a <c>meta</c> block, which draws a thread of its own,
    /// and one without, which does not.</summary>
    private const string Context = """
        # Tasks

        ```meta
        type: context
        status: draft
        ```

        The tasks context.

        ## Owner

        ```meta
        type: user
        ```

        Asks what comes first.

        ## Dependencies

        Who the owner answers to.
        """;

    private const string InvariantsPath = ".domain/tasks/domain.invariants.md";

    private const string Domain = """
        # Domain: Tasks

        ```meta
        type: domain
        status: draft
        ```

        What the tasks context is.

        ## Task

        ```meta
        type: aggregate
        status: draft
        ```

        A refined, actionable item.
        """;

    private const string Invariants = """
        # Invariants

        ```meta
        type: invariants
        status: draft
        ```

        ## Task

        ```meta
        type: invariants
        related: [.domain/tasks/domain.md#task]
        ```

        ### Invariant: A new task starts in draft

        ```meta
        type: invariant
        ```

        A task is created in draft.

        Enforced at: constructor
        """;

    private const string RequirementsPath = ".domain/tasks/requirements.md";

    private const string Requirements = """
        # Requirements

        ```meta
        type: requirements
        ```

        ## Capture

        ```meta
        type: requirements
        related: [.domain/tasks/features.md#capture]
        ```

        ### Requirement: A captured task keeps its words

        ```meta
        type: requirement
        ```

        The system SHALL keep a captured task's `words` as written.

        ### Requirement: A captured task has a home

        ```meta
        type: requirement
        ```
        """;

    private static readonly IReadOnlyList<MdBlock> RequirementBlocks = MarkdownPreview.ParseDocument(Requirements);

    private static readonly IReadOnlyList<MdBlock> Blocks = MarkdownPreview.ParseDocument(Features);

    private static readonly IReadOnlyList<MdBlock> ContextBlocks = MarkdownPreview.ParseDocument(Context);

    private static readonly IReadOnlyList<MdBlock> InvariantBlocks = MarkdownPreview.ParseDocument(Invariants);

    private static readonly int CaptureHeading = IndexOf(block => block is MdHeading heading && MarkdownRender.PlainText(heading.Content) == "Capture");

    private static readonly int SecondParagraph = IndexOf(block => block is MdParagraph paragraph && MarkdownRender.PlainText(paragraph.Content) == "One line, then Enter.");

    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Leaving_a_remark_on_a_card()
    {
        using var harness = CreateHarness();
        var view = harness.RenderFeatures();
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DetailAdd)), Patience);
        Assert.Empty(view.FindAll(BoardMark));

        await view.InvokeAsync(() => view.Find(DetailAdd).Click());
        var draft = Assert.Single(harness.Store.List(Alias, FeaturesPath));
        await TypeAsync(view, $"[data-testid='markdown-comment-editor-{draft.Id:D}']", "Still true?");

        var stored = Assert.Single(harness.Store.List(Alias, FeaturesPath));
        Assert.Equal("Still true?", stored.Body);
        Assert.Equal(CaptureHeading, stored.BlockIndex);
        Assert.Equal(MdBlockDigest.Of(Blocks, CaptureHeading), stored.BlockHash);
        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);

        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-written']").Click());
        view.WaitForAssertion(() => Assert.Contains("Capture", RowOf(view, stored.Id).TextContent, StringComparison.Ordinal), Patience);
    }

    [Fact]
    public async Task A_remark_left_in_as_written_on_the_heading()
    {
        using var harness = CreateHarness();
        var view = harness.RenderFeatures();
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DetailAdd)), Patience);

        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-written']").Click());
        view.WaitForAssertion(() => Assert.Single(view.FindAll($"[data-testid='markdown-comment-{CaptureHeading}']")), Patience);
        await view.InvokeAsync(() => view.Find($"[data-testid='markdown-comment-{CaptureHeading}']").Click());
        var draft = Assert.Single(harness.Store.List(Alias, FeaturesPath));
        await TypeAsync(view, $"[data-testid='markdown-comment-editor-{draft.Id:D}']", "Is this still true?");
        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-units']").Click());

        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);
        Assert.Contains("Is this still true?", view.Find(DetailThread).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_remark_on_a_paragraph_inside_the_chapter()
    {
        using var harness = CreateHarness();
        Seed(harness.Store, SecondParagraph, "Two lines, surely?");

        var view = harness.RenderFeatures();

        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);
        Assert.Contains("Two lines, surely?", view.Find(DetailThread).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replying_to_and_resolving_a_remark_from_the_card()
    {
        using var harness = CreateHarness();
        var first = Seed(harness.Store, CaptureHeading, "Still true?");
        Seed(harness.Store, CaptureHeading, "Name the shortcut.");
        var view = harness.RenderFeatures();
        view.WaitForAssertion(() => Assert.Equal("2", OpenCount(view)), Patience);

        await view.InvokeAsync(() => view.Find($"[data-testid='markdown-comment-reply-start-{first.Id:D}']").Click());
        await TypeAsync(view, $"[data-testid='markdown-comment-reply-editor-{first.Id:D}']", "Agreed.");
        await view.InvokeAsync(() => view.Find($"[data-testid='markdown-comment-resolve-{first.Id:D}']").Click());

        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);
        var reply = view.Find($"[data-testid='markdown-comment-reply-{first.Id:D}-0']");
        Assert.Contains("Agreed.", reply.TextContent, StringComparison.Ordinal);
        Assert.Contains("You", reply.QuerySelector(".md-comment__author")?.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_and_deleting_a_remark_from_the_card()
    {
        using var harness = CreateHarness();
        var kept = Seed(harness.Store, CaptureHeading, "Is this right?");
        var dropped = Seed(harness.Store, CaptureHeading, "Drop this");
        var view = harness.RenderFeatures();
        view.WaitForAssertion(() => Assert.Equal("2", OpenCount(view)), Patience);

        await view.InvokeAsync(() => view.Find($"[data-testid='markdown-comment-edit-{kept.Id:D}']").Click());
        await TypeAsync(view, $"[data-testid='markdown-comment-editor-{kept.Id:D}']", "Right?");
        await view.InvokeAsync(() => view.Find($"[data-testid='markdown-comment-delete-{dropped.Id:D}']").Click());

        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);
        Assert.DoesNotContain("Drop this", view.Markup, StringComparison.Ordinal);

        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-written']").Click());
        view.WaitForAssertion(() => Assert.Contains("Right?", RowOf(view, kept.Id).TextContent, StringComparison.Ordinal), Patience);
        Assert.Contains("Capture", RowOf(view, kept.Id).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Drop this", view.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_remark_left_on_a_named_branch()
    {
        using var harness = CreateHarness(DevbookSourceKind.Branch, branch: Branch);
        Seed(harness.Store, CaptureHeading, "Left on the default branch.");
        Seed(harness.Store, CaptureHeading, "Left on the feature branch.", Branch);
        var view = harness.RenderFeatures();

        view.WaitForAssertion(() => Assert.Contains("Left on the feature branch.", view.Find(DetailThread).TextContent, StringComparison.Ordinal), Patience);
        Assert.DoesNotContain("Left on the default branch.", view.Markup, StringComparison.Ordinal);

        await view.InvokeAsync(() => view.Find(DetailAdd).Click());

        Assert.Equal(2, harness.Store.List(Alias, FeaturesPath, Branch).Count);
        Assert.Single(harness.Store.List(Alias, FeaturesPath));
    }

    [Fact]
    public void An_archived_repository()
    {
        using var harness = CreateHarness(archived: true);
        Seed(harness.Store, CaptureHeading, "Kept from before the archive.");
        var view = harness.RenderFeatures();

        view.WaitForAssertion(() => Assert.Equal("1", OpenCount(view)), Patience);
        Assert.Contains("Kept from before the archive.", view.Find(DetailThread).TextContent, StringComparison.Ordinal);
        Assert.Empty(view.FindAll("[data-testid='domain-card-remark-add']"));
        Assert.Empty(view.FindAll("[data-md-select]"));
        Assert.Empty(view.FindAll("[data-remark-chapter]"));
        Assert.Empty(view.FindAll("[data-testid^='markdown-comment-resolve-']"));
        Assert.Empty(view.FindAll("[data-testid^='markdown-comment-edit-']"));
        Assert.Empty(view.FindAll("[data-testid^='markdown-comment-reply-start-']"));
        Assert.Empty(view.FindAll("[data-testid^='markdown-comment-delete-']"));
    }

    [Fact]
    public async Task A_remark_on_a_feature_shows_on_its_behaviour_node_and_one_can_be_added_there()
    {
        using var harness = CreateHarness();
        Seed(harness.Store, CaptureHeading, "Still true?");
        var view = harness.RenderBehaviour();

        view.WaitForAssertion(() => Assert.Equal("1", MarkCount(view.Find(CaptureNode))), Patience);
        Assert.Null(view.Find(CaptureNode).QuerySelector("button [data-testid='domain-card-remark-mark']"));

        await view.InvokeAsync(() => view.Find($"{CaptureNode} [data-testid='domain-behaviour-feature-trigger']").Click());
        var thread = $"{CaptureNode} [data-testid='domain-behaviour-feature-body'] [data-testid='domain-card-remarks']";
        view.WaitForAssertion(() => Assert.Contains("Still true?", view.Find(thread).TextContent, StringComparison.Ordinal), Patience);

        await view.InvokeAsync(() => view.Find($"{CaptureNode} [data-testid='domain-behaviour-feature-body'] > .domain-behaviour__opening > [data-testid='domain-card-remark-add']").Click());

        var added = Assert.Single(harness.Store.List(Alias, FeaturesPath), remark => remark.Body is not { Length: > 0 });
        Assert.Equal(CaptureHeading, added.BlockIndex);
        Assert.Equal(MdBlockDigest.Of(Blocks, CaptureHeading), added.BlockHash);
    }

    [Fact]
    public async Task A_remark_on_a_rule_shows_on_its_row_and_counts_on_its_group_card()
    {
        using var harness = CreateHarness();
        var rule = IndexOf(InvariantBlocks, block => block is MdHeading heading && MarkdownRender.PlainText(heading.Content) == "Invariant: A new task starts in draft");
        var remark = harness.Store.Add(Alias, InvariantsPath, rule, "someone", MdBlockDigest.Of(InvariantBlocks, rule));
        harness.Store.Edit(remark.Id, "Even when copied?");

        var view = await harness.RenderAlwaysTrueAsync();

        view.WaitForAssertion(() => Assert.Equal("1", MarkCount(view.Find(RuleRow))), Patience);
        Assert.Equal("1", MarkCount(view.Find(GroupHeader)));
        Assert.Contains("Even when copied?", view.Find(GroupThread).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_remark_added_from_a_group_card_goes_on_the_groups_heading()
    {
        using var harness = CreateHarness();
        var view = await harness.RenderAlwaysTrueAsync();
        view.WaitForAssertion(() => Assert.Single(view.FindAll($"{GroupHeader} [data-testid='domain-card-remark-add']")), Patience);

        await view.InvokeAsync(() => view.Find($"{GroupHeader} [data-testid='domain-card-remark-add']").Click());

        var group = IndexOf(InvariantBlocks, block => block is MdHeading heading && MarkdownRender.PlainText(heading.Content) == "Task");
        var added = Assert.Single(harness.Store.List(Alias, InvariantsPath));
        Assert.Equal(group, added.BlockIndex);
        Assert.Equal(MdBlockDigest.Of(InvariantBlocks, group), added.BlockHash);
    }

    [Fact]
    public async Task Every_remark_on_a_context_file_shows_once_on_its_page()
    {
        using var harness = CreateHarness();
        string[] passages = ["The tasks context.", "Asks what comes first.", "Who the owner answers to."];
        foreach (var passage in passages)
        {
            var index = IndexOf(ContextBlocks, block => block is MdParagraph paragraph && MarkdownRender.PlainText(paragraph.Content) == passage);
            var remark = harness.Store.Add(Alias, ContextPath, index, "someone", MdBlockDigest.Of(ContextBlocks, index));
            harness.Store.Edit(remark.Id, $"On: {passage}");
        }

        var view = harness.RenderContext();

        view.WaitForAssertion(
            () => Assert.All(harness.Store.List(Alias, ContextPath), remark =>
                Assert.Single(view.FindAll($"{ContextThread} [data-testid='markdown-comment-body-{remark.Id:D}']"))),
            Patience);

        await view.InvokeAsync(() => Assert.Single(view.FindAll("[data-testid='domain-context-page-header'] [data-testid='domain-card-remark-add']")).Click());

        var added = Assert.Single(harness.Store.List(Alias, ContextPath), remark => remark.Body is not { Length: > 0 });
        Assert.Equal(0, added.BlockIndex);
    }

    [Fact]
    public async Task Starting_a_remark_on_the_words_selected_in_a_card()
    {
        using var harness = CreateHarness();
        var view = harness.RenderFeatures();
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DetailAdd)), Patience);
        var card = view.Find("[data-testid='domain-feature-detail']").GetAttribute("data-remark-chapter")!;

        var selection = view.FindComponent<DomainRemarkSelection>();
        await view.InvokeAsync(() => selection.Instance.CommentOnSelectionAsync(card, "then Enter"));

        var draft = Assert.Single(harness.Store.List(Alias, FeaturesPath));
        Assert.Equal(SecondParagraph, draft.BlockIndex);
        Assert.Equal(MdBlockDigest.Of(Blocks, SecondParagraph), draft.BlockHash);
        await TypeAsync(view, $"[data-testid='markdown-comment-editor-{draft.Id:D}']", "Two lines, surely?");
        Assert.Contains("then Enter", view.Find($"{DetailThread} .md-comment__quote").TextContent, StringComparison.Ordinal);

        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-written']").Click());
        view.WaitForAssertion(() => Assert.Contains("One line, then Enter.", RowOf(view, draft.Id).TextContent, StringComparison.Ordinal), Patience);
    }

    [Fact]
    public async Task Words_selected_in_an_unfolded_requirement()
    {
        using var harness = CreateHarness();
        var view = await RenderRequirementAsync(harness, "a-captured-task-keeps-its-words");
        var node = view.Find(Node("a-captured-task-keeps-its-words"));
        var sentence = node.QuerySelector("[data-testid='domain-behaviour-requirement-body'] p")!.TextContent.Trim();

        await view.InvokeAsync(() => view.FindComponent<DomainRemarkSelection>().Instance
            .CommentOnSelectionAsync(node.GetAttribute("data-remark-chapter")!, sentence));

        var draft = Assert.Single(harness.Store.List(Alias, RequirementsPath));
        Assert.Equal("The system SHALL keep a captured task's words as written.", draft.Quote);
        Assert.Equal(IndexOf(RequirementBlocks, block => block is MdParagraph), draft.BlockIndex);
    }

    [Theory]
    [InlineData("a-captured-task-keeps-its-words")]
    [InlineData("a-captured-task-has-a-home")]
    public async Task An_unfolded_requirements_icon_stands_in_its_body_and_not_beside_its_line(string requirement)
    {
        using var harness = CreateHarness();

        var view = await RenderRequirementAsync(harness, requirement);

        var icon = Assert.Single(view.FindAll($"{Node(requirement)} [data-testid='domain-card-remark-add']"));
        Assert.Equal("domain-behaviour-requirement-body", icon.ParentElement!.ParentElement!.GetAttribute("data-testid"));
        Assert.Empty(view.FindAll($"{Node(requirement)} > .domain-behaviour__remarks button"));
    }

    [Fact]
    public async Task An_archived_repositorys_unfolded_requirement_offers_no_icon()
    {
        using var harness = CreateHarness(archived: true);

        var view = await RenderRequirementAsync(harness, "a-captured-task-has-a-home", readOnly: true);

        Assert.Empty(view.FindAll("[data-testid='domain-card-remark-add']"));
        Assert.Empty(view.FindAll($"{Node("a-captured-task-has-a-home")} .domain-behaviour__opening"));
    }

    private static string Node(string requirement) =>
        $"[data-testid='domain-behaviour-requirement'][data-key='tasks/requirements.md#requirement-{requirement}']";

    /// <summary>The Behaviour page on its Requirements root with one requirement unfolded.</summary>
    private static async Task<IRenderedComponent<DomainView>> RenderRequirementAsync(Harness harness, string requirement, bool readOnly = false)
    {
        var view = harness.RenderBehaviour();
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-behaviour-root-requirements']")), Patience);
        await view.InvokeAsync(() => view.Find("[data-testid='domain-behaviour-root-requirements']").Click());
        await view.InvokeAsync(() => view.Find($"{Node(requirement)} [data-testid='domain-behaviour-requirement-trigger']").Click());
        if (!readOnly) view.WaitForAssertion(() => Assert.NotNull(view.Find(Node(requirement)).GetAttribute("data-remark-chapter")), Patience);
        return view;
    }

    // --- Fixtures --------------------------------------------------------------

    private const string DetailAdd = "[data-testid='domain-feature-detail'] [data-testid='domain-card-remark-add']";
    private const string DetailThread = "[data-testid='domain-feature-detail'] [data-testid='domain-card-remarks']";
    private const string ContextThread = "[data-testid='domain-context-page-header'] [data-testid='domain-card-remarks']";
    private const string CaptureNode = "[data-testid='domain-behaviour-feature'][data-key='tasks/features.md#capture']";
    private const string RuleRow = "[data-testid='domain-rule']";
    private const string GroupHeader = "[data-testid='domain-rule-group'] .domain-rules__header";
    private const string GroupThread = "[data-testid='domain-rule-group'] > [data-testid='domain-card-remarks']";
    private const string BoardMark = "[data-testid='domain-features-board'] [data-testid='domain-card-remark-mark']";

    /// <summary>The open count Capture's card mark reads; only Capture has remarks.</summary>
    private static string OpenCount(IRenderedComponent<DomainView> view) =>
        Assert.Single(view.FindAll(BoardMark)).QuerySelector(".devbook-remark-mark__pill")?.TextContent ?? string.Empty;

    /// <summary>The open count a card's mark reads.</summary>
    private static string MarkCount(IElement card) =>
        card.QuerySelector("[data-testid='domain-card-remark-mark'] .devbook-remark-mark__pill")?.TextContent ?? string.Empty;

    /// <summary>The block row As written draws a remark in.</summary>
    private static IElement RowOf(IRenderedComponent<DomainView> view, Guid id) =>
        view.Find($"[data-testid='domain-chapter-file'] [data-testid='markdown-comment-body-{id:D}']").Closest(".md-block-row")
            ?? throw new InvalidOperationException("The remark is in no block row.");

    private static async Task TypeAsync(IRenderedComponent<DomainView> view, string selector, string text)
    {
        view.WaitForAssertion(() => Assert.Single(view.FindAll(selector)), Patience);
        await view.InvokeAsync(() => view.Find(selector).Input(text));
        await view.InvokeAsync(() => view.Find(selector).KeyDown(new KeyboardEventArgs { Key = "Enter" }));
    }

    private static DevbookAnnotation Seed(IDevbookAnnotationStore store, int index, string body, string? branch = null)
    {
        var remark = store.Add(Alias, FeaturesPath, index, "someone", MdBlockDigest.Of(Blocks, index), branch: branch);
        store.Edit(remark.Id, body);
        return remark;
    }

    private static int IndexOf(Func<MdBlock, bool> match) => IndexOf(Blocks, match);

    private static int IndexOf(IReadOnlyList<MdBlock> blocks, Func<MdBlock, bool> match)
    {
        for (var index = 0; index < blocks.Count; index++)
        {
            if (match(blocks[index])) return index;
        }

        throw new InvalidOperationException("The fixture has no such block.");
    }

    private Harness CreateHarness(DevbookSourceKind source = DevbookSourceKind.LocalFolder, bool archived = false, string? branch = null)
    {
        var temp = new TemporaryDirectory("backlog-domain-view-card-remarks");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "context.md"), Context);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "features.md"), Features);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "requirements.md"), Requirements);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), Domain);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.invariants.md"), Invariants);

        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var onBranch = source is DevbookSourceKind.Branch;
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = onBranch ? null : root,
            UseLocalDevbookFolder = !onBranch,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var folders = new StubFolderSource(root, source) { Archived = archived, Branch = branch };
        var store = new SessionDevbookAnnotationStore();

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new WorkspaceSettingsStore(Path.Combine(root, "store")));
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IAppFeatureSettings>(
            new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json")));
        context.Services.AddSingleton(new DomainDevbookStore(folders));
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        context.Services.AddSingleton<IDevbookAnnotationStore>(store);

        return new Harness(context, store);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    private sealed record Harness(BunitContext Context, SessionDevbookAnnotationStore Store) : IDisposable
    {
        public IRenderedComponent<DomainView> RenderFeatures() =>
            Context.Render<DomainView>(parameters => parameters
                .Add(view => view.RepositoryAlias, Alias)
                .Add(view => view.SelectedPath, "tasks/features.md"));

        public IRenderedComponent<DomainView> RenderContext() =>
            Context.Render<DomainView>(parameters => parameters
                .Add(view => view.RepositoryAlias, Alias)
                .Add(view => view.SelectedPath, "tasks/context.md"));

        /// <summary>The Task aggregate's Always true tab on the Domain page.</summary>
        public async Task<IRenderedComponent<DomainView>> RenderAlwaysTrueAsync()
        {
            var view = Context.Render<DomainView>(parameters => parameters
                .Add(view => view.RepositoryAlias, Alias)
                .Add(view => view.SelectedPath, "tasks/domain.md"));
            view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-unit-always-true-tab']")), Patience);
            await view.InvokeAsync(() => view.Find("[data-testid='domain-unit-always-true-tab']").Click());
            view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-rule-group']")), Patience);
            return view;
        }

        /// <summary>The context's Behaviour row, with the <c>behaviour-view</c> flag on.</summary>
        public IRenderedComponent<DomainView> RenderBehaviour()
        {
            Assert.Null(Context.Services.GetRequiredService<IAppFeatureSettings>().SetEnabled(DevbookFeatures.BehaviourView, true));
            return Context.Render<DomainView>(parameters => parameters
                .Add(view => view.RepositoryAlias, Alias)
                .Add(view => view.SelectedPath, DevbookMenu.BehaviourRowPath("tasks")));
        }

        public void Dispose() => Context.Dispose();
    }
}
