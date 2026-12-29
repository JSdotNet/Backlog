using Backlog.Desktop.UI.Devbook;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Replication;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A review folder in the Devbook pane (local ADR 0089 §4–§5): one tab per folder
/// the registry lists, after the section tabs, opening onto a read-only panel
/// whose records in adr/ and tdr/ carry their state (local ADR 0089 §12).
/// </summary>
public sealed class ReviewFolderDevbookTests : IDisposable
{
    private const string DebtRecord = "defaults/tdr/0001-sync-lag.md";
    private const string DecisionRecord = "defaults/adr/0001-use-sqlite.md";

    /// <summary>The repository the requirement scenarios name.</summary>
    private const string AppDefaults = "app-defaults";

    private readonly List<TemporaryDirectory> _temps = [];

    // --- the tab and the menu ----------------------------------------------------

    [Fact]
    public void A_review_folder_is_a_tab_after_the_section_tabs()
    {
        var (gitHub, settings, root) = Repository();
        var scope = new DevbookScope(gitHub, new DevbookFolderSource(gitHub, settings), Features(root));

        var areas = scope.VisibleAreas("backlog");

        Assert.Equal(new DevbookArea("review/defaults", "defaults"), areas[^1]);
        Assert.All(areas.SkipLast(1), area => Assert.False(DevbookTabKeys.IsReviewTabKey(area.Key)));
        Assert.Contains("backlog", scope.DevbookRepositoryAliases());
    }

    [Fact]
    public async Task The_menu_lists_a_review_folder_after_the_sections_with_paths_inside_it()
    {
        var (gitHub, settings, _) = Repository();
        var menu = new DevbookMenu(new DevbookFolderSource(gitHub, settings));

        var tree = await menu.LoadAsync(["design", "review/defaults"], "backlog", TestContext.Current.CancellationToken);

        Assert.Equal(["design", "review/defaults"], tree.Roots.Select(node => node.AreaKey));
        var review = tree.Roots[^1];
        Assert.True(review.Available);
        Assert.Equal("defaults", review.Label);
        Assert.Contains(review.Children, node => node.Kind == DevbookMenuNodeKind.File && node.Path == "guide.md");
        Assert.DoesNotContain(review.Children, node => node.Path.StartsWith('.'));
        var tdr = Assert.Single(review.Children, node => node.Kind == DevbookMenuNodeKind.Folder && node.Path == "tdr");
        Assert.Contains(tdr.Children, node => node.Path == "tdr/0001-sync-lag.md");
    }

    // --- the panel ----------------------------------------------------------------

    /// <summary>A clone with Edit switched on still offers no Edit: a review
    /// folder is read-only by decision, not by source.</summary>
    [Fact]
    public void A_clone_with_editing_on()
    {
        // Given: app-defaults has a local clone and lists the review folder defaults, with Devbook editing on.
        using var context = Panel(out _, alias: AppDefaults);

        // When
        var component = Render(context, "guides/setup.md", AppDefaults);

        // Then
        component.WaitForAssertion(() => Assert.Contains("How the defaults are set up.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='review-folder-file-edit']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
    }

    /// <summary>The remark is kept in the app's store under the file's repository
    /// path, the key every device's store replicates it under: offered to a second
    /// device's store the way replication hands a remark over, it shows on that
    /// device's copy of the file.</summary>
    [Fact]
    public void No_section_reads_the_file()
    {
        // Given: app-defaults lists the review folder defaults, and no section points into it.
        using var context = Panel(out _, alias: AppDefaults);
        var annotations = new SessionDevbookAnnotationStore();
        context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);
        var component = Render(context, "guides/setup.md", AppDefaults);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));

        // When: the reader leaves a remark on defaults/guides/setup.md.
        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());
        component.WaitForAssertion(() => Assert.Single(annotations.List(AppDefaults, "defaults/guides/setup.md")));
        var editor = $"[data-testid='markdown-comment-editor-{annotations.List(AppDefaults, "defaults/guides/setup.md")[0].Id}']";
        component.WaitForElement(editor).Input("Check the setup order.");
        component.WaitForElement(editor).KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        // Then: the remark is kept for defaults/guides/setup.md, and it shows there on every device.
        component.WaitForAssertion(() => Assert.Equal("Check the setup order.", Assert.Single(annotations.List(AppDefaults, "defaults/guides/setup.md")).Body));
        var remark = Assert.Single(annotations.List(AppDefaults, "defaults/guides/setup.md"));
        Assert.Equal("defaults/guides/setup.md", remark.ChapterPath);
        using var secondDevice = Panel(out _, alias: AppDefaults);
        var secondStore = new SessionDevbookAnnotationStore();
        secondDevice.Services.AddSingleton<IDevbookAnnotationStore>(secondStore);
        var replication = new Backlog.Modules.Devbook.Remarks.DevbookAnnotationReplication(secondStore);
        Assert.All(annotations.ListChangedSince(DateTimeOffset.MinValue), copy => Assert.True(replication.Offer(copy)));
        var onSecondDevice = Render(secondDevice, "guides/setup.md", AppDefaults);
        onSecondDevice.WaitForAssertion(() => Assert.Contains(
            "Check the setup order.",
            onSecondDevice.Find($"[data-testid='markdown-comment-body-{remark.Id}']").TextContent,
            StringComparison.Ordinal));
    }

    /// <summary>A reply on a review folder's file is the person's, folded under the
    /// remark it answers and read back as its last reply by "You".</summary>
    [Fact]
    public async Task A_reply_on_a_review_folders_file_shows_as_the_last_reply_by_you()
    {
        await using var context = Panel(out _, alias: AppDefaults);
        var annotations = new SessionDevbookAnnotationStore();
        var remark = annotations.Add(AppDefaults, "defaults/guides/setup.md", 0, "someone");
        annotations.Edit(remark.Id, "Check the setup order.");
        context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);
        var component = Render(context, "guides/setup.md", AppDefaults);
        var start = $"[data-testid='markdown-comment-reply-start-{remark.Id:D}']";
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(start)));

        // Awaited: the sync Click, Input and KeyDown drop the dispatch's task, so a
        // renderer still busy with the load's render leaves the box unrendered.
        await component.Find(start).ClickAsync(new());
        var box = $"[data-testid='markdown-comment-reply-editor-{remark.Id:D}']";
        await component.WaitForElement(box).InputAsync(new() { Value = "Done in that order." });
        await component.WaitForElement(box).KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        component.WaitForAssertion(() => Assert.Equal(
            "You",
            component.Find($"[data-testid='markdown-comment-reply-{remark.Id:D}-0'] .md-comment__author").TextContent));
        var (note, replies) = DevbookNoteReplies.Split(annotations.Find(remark.Id)!.Body);
        Assert.Equal("Check the setup order.", note);
        Assert.Equal((DevbookLocalAuthor.Name, "Done in that order."), (Assert.Single(replies).By, replies[0].Body));
    }

    /// <summary>requirements.md#requirement-only-a-record-in-adr-or-tdr-carries-a-state.</summary>
    [Fact]
    public void Any_other_file()
    {
        // Given: Devbook status is on, and app-defaults lists the review folder defaults.
        using var context = Panel(out _, alias: AppDefaults);
        context.Services.AddSingleton<IDevbookAnnotationStore>(new SessionDevbookAnnotationStore());

        // When: the reader opens defaults/guides/setup.md.
        var component = Render(context, "guides/setup.md", AppDefaults);

        // Then
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    /// <summary>requirements.md#requirement-only-a-record-in-adr-or-tdr-carries-a-state.</summary>
    [Fact]
    public void A_history_file()
    {
        // Given: Devbook status is on, and app-defaults lists the review folder defaults.
        using var context = Panel(out _, alias: AppDefaults);

        // When: the reader opens a decision record's history file.
        var component = Render(context, "arc42/adr/history/0001-tokens.md", AppDefaults);

        // Then
        component.WaitForAssertion(() => Assert.Contains("The first tokens.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    [Fact]
    public void A_debt_record_in_a_review_folder_takes_its_state_keyed_by_its_repository_path()
    {
        using var context = Panel(out var subjects);

        var component = Render(context, "tdr/0001-sync-lag.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");

        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get("backlog", DevbookSubject.Debt(DebtRecord))?.State));
    }

    /// <summary>requirements.md#requirement-only-a-record-in-adr-or-tdr-carries-a-state.
    /// A decision record's state is read-only in the panel (local ADR 0089 §5, §12).</summary>
    [Fact]
    public void A_decision_record_in_a_review_folder()
    {
        // Given: Devbook status is on, app-defaults lists the review folder defaults, and its decision record has a state.
        using var context = Panel(out var subjects, alias: AppDefaults);
        var at = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var decision = DevbookSubject.Decision(DecisionRecord, 42);
        subjects.Apply(new DevbookSubjectState(DevbookSubject.IdFor(AppDefaults, decision), AppDefaults, decision, "accepted", "someone", at, null, null, at));

        // When: the reader opens the decision record in the review folder's tab.
        var component = Render(context, "adr/0001-use-sqlite.md", AppDefaults);

        // Then: its decision state is shown and cannot be set there.
        component.WaitForAssertion(() => Assert.Equal("accepted", component.Find("[data-testid='devbook-subject-state']").TextContent.Trim()));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    /// <summary>Archived (local ADR 0102 §2): the file reads, and neither a remark
    /// nor a state is offered.</summary>
    [Fact]
    public void An_archived_repository_withdraws_remarks_and_state()
    {
        using var context = Panel(out _, archived: true);

        var component = Render(context, "tdr/0001-sync-lag.md");

        component.WaitForAssertion(() => Assert.Contains("The deployed service lags.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    [Fact]
    public void A_file_outside_the_folder_is_not_read()
    {
        using var context = Panel(out _);

        var component = Render(context, "../secret.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='review-folder-empty']")));
        Assert.DoesNotContain("Not for the review folder.", component.Markup, StringComparison.Ordinal);
    }

    // --- the pane -------------------------------------------------------------------

    [Fact]
    public async Task The_pane_opens_a_review_tab_onto_the_review_folder_panel()
    {
        await using var context = Pane();

        var component = context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, "backlog"));
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[id='tab-review/defaults']")));

        await component.InvokeAsync(() => component.Find("[id='tab-review/defaults']").Click());
        component.WaitForAssertion(() => Assert.Contains(
            component.FindAll(".devbook-menu__item--file"),
            item => item.TextContent.Contains("Guide", StringComparison.OrdinalIgnoreCase)));

        await component.InvokeAsync(() => component.FindAll(".devbook-menu__item--file")
            .First(item => item.TextContent.Contains("Guide", StringComparison.OrdinalIgnoreCase))
            .Click());

        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='review-folder-panel']"));
            Assert.Contains("How the defaults are read.", component.Find("[data-testid='review-folder-panel']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>requirements.md#requirement-a-repository-with-nothing-to-browse-says-so:
    /// the pane's words are "Turn on Devbook in Settings to read the repository's
    /// devbook here."</summary>
    [Fact]
    public async Task Nothing_switched_on()
    {
        // Given: a repository with every area switched off and no review folder.
        await using var context = Pane(sectionEnabled: _ => false, reviewFolder: false);

        // When
        var component = context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, "backlog"));

        // Then
        component.WaitForAssertion(() => Assert.Contains(
            "Turn on Devbook in Settings to read the repository's devbook here.",
            component.Find(".devbook-empty").TextContent,
            StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[role='tab']"));
        Assert.All(component.FindAll("[role='tablist']"), strip => Assert.Empty(strip.Children));
    }

    [Fact]
    public async Task Only_a_review_folder()
    {
        // Given: a repository with every area switched off and the review folder defaults listed.
        await using var context = Pane(sectionEnabled: _ => false);

        // When
        var component = context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, "backlog"));

        // Then
        component.WaitForAssertion(() => Assert.Equal(
            "defaults",
            Assert.Single(component.FindAll("[role='tab']")).TextContent.Trim()));
        Assert.Single(component.FindAll("[id='tab-review/defaults']"));
    }

    /// <summary>requirements.md#requirement-review-folders-follow-the-repository-to-every-device:
    /// the second device learns the folder from the registry document alone, has no
    /// clone, and reads the folder from the snapshot of the repository's branch.</summary>
    [Fact]
    public async Task A_device_with_no_clone()
    {
        // Given: the person adds the review folder defaults to app-defaults on one device.
        var temp = new TemporaryDirectory("review-folder-second-device-tests");
        _temps.Add(temp);
        var root = temp.Path;
        var first = new GitHubSettingsStore(Path.Combine(root, "a", "local", "github.json"), () => Path.Combine(root, "a", "workspace"));
        Assert.IsType<Ok>(first.SetRepositories([new GitHubRepositoryRef("app-defaults", "JSdotNet", "app-defaults")]).Value);
        Assert.IsType<Ok>(first.AddReviewFolder("app-defaults", "defaults").Value);
        var second = new GitHubSettingsStore(Path.Combine(root, "b", "local", "github.json"), () => Path.Combine(root, "b", "workspace"));
        var branch = new BranchSnapshot(Path.Combine(root, "snapshot"), ("defaults/guides/setup.md", "# Setup\n\nRead from the branch.\n"));

        // When: a second device with no clone of app-defaults syncs.
        var copy = first.ReadReplica(GitHubSharedDocument.Registry);
        Assert.NotNull(copy);
        Assert.Equal(ReplicaOutcome.Taken, second.ApplyReplica(GitHubSharedDocument.Registry, copy));

        // Then: the second device shows the defaults tab, read from the repository's branch.
        await using var context = PaneOn(second, new WorkspaceSettingsStore(Path.Combine(root, "b", "store")), branch, root);
        Assert.Null(second.Current.Find("app-defaults")!.CloneDirectory);
        var pane = context.Render<DevbookPane>(parameters => parameters.Add(p => p.RepositoryAlias, "app-defaults"));
        pane.WaitForAssertion(() => Assert.Equal("defaults", Assert.Single(pane.FindAll("[id='tab-review/defaults']")).TextContent.Trim()));
        var file = context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, "app-defaults")
            .Add(panel => panel.Folder, "defaults")
            .Add(panel => panel.SelectedPath, "guides/setup.md"));
        file.WaitForAssertion(() => Assert.Contains("Read from the branch.", file.Markup, StringComparison.Ordinal));
        Assert.Equal(DevbookSourceKind.Branch, context.Services.GetRequiredService<IDevbookFolderSource>().Resolve(DevbookReviewFolders.Key("defaults"), "app-defaults").Source);
    }

    // --- links (requirements.md#requirement-a-link-between-a-review-folders-pages-opens-in-it) ---

    [Fact]
    public async Task A_link_to_another_page_of_the_folder()
    {
        await using var context = Pane();
        var component = await OpenLinksPageAsync(context);

        await FollowAsync(component, "ADR 1");

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[id='tab-review/defaults']").GetAttribute("aria-selected"));
            Assert.Contains("One file per device.", component.Find("[data-testid='review-folder-panel']").TextContent, StringComparison.Ordinal);
        });
        Assert.Empty(context.RecordedCalls(DevbookPane.RevealHeadingFunction));
    }

    [Theory]
    [InlineData("Steps", "steps", "guides/setup.md", "How the defaults are set up.")]
    [InlineData("Further down", "further-down", "links.md", "Links of every kind.")]
    public async Task A_link_to_a_heading(string link, string slug, string page, string text)
    {
        await using var context = Pane();
        var component = await OpenLinksPageAsync(context);

        await FollowAsync(component, link);

        component.WaitForAssertion(() =>
        {
            Assert.Contains(text, component.Find("[data-testid='review-folder-panel']").TextContent, StringComparison.Ordinal);
            var reveal = Assert.Single(context.RecordedCalls(DevbookPane.RevealHeadingFunction));
            Assert.Equal([slug, page], reveal.Arguments.Skip(1));
        });
    }

    [Fact]
    public async Task A_link_into_the_devbook()
    {
        await using var context = Pane();
        var component = await OpenLinksPageAsync(context);

        await FollowAsync(component, "Colours");

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("#tab-design").GetAttribute("aria-selected"));
            Assert.Contains("Palette prose.", component.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_link_that_leaves_both()
    {
        await using var context = Pane();
        var component = await OpenLinksPageAsync(context);

        var inert = component.FindAll("[data-testid='review-folder-panel'] .md-link--inert").Select(link => link.TextContent.Trim());

        Assert.Equal(["Secret", "Outside", "Picture", "Script"], inert);
    }

    /// <summary>A folder named like a section's undotted alias: its pages are its own,
    /// so the link stays in its tab rather than opening the Design section.</summary>
    [Fact]
    public async Task A_link_in_a_folder_named_like_a_section_stays_in_the_folder()
    {
        await using var context = AliasPanel("design", arc42Path: null, out _, out _);
        DevbookChapterLink? followed = null;
        var component = context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, "backlog")
            .Add(panel => panel.Folder, "design")
            .Add(panel => panel.SelectedPath, "brief.md")
            .Add(panel => panel.OnNavigateToChapter, target => followed = target));

        await component.WaitForElement("button.devbook-ref--action").ClickAsync(new());

        Assert.Equal(new DevbookChapterLink("review/design", "design/tdr/0001-x.md", null), followed);
        Assert.Equal("tdr/0001-x.md", followed!.RelativePath);
    }

    private static async Task<IRenderedComponent<DevbookPane>> OpenLinksPageAsync(BunitContext context)
    {
        var component = context.Render<DevbookPane>(parameters => parameters
            .Add(pane => pane.RepositoryAlias, "backlog"));
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[id='tab-review/defaults']")));
        await component.InvokeAsync(() => component.Find("[id='tab-review/defaults']").Click());

        component.WaitForAssertion(() => Assert.NotEmpty(LinksRow()));
        await component.InvokeAsync(() => LinksRow().First().Click());
        component.WaitForAssertion(() => Assert.Contains("Links of every kind.", component.Markup, StringComparison.Ordinal));
        return component;

        IEnumerable<AngleSharp.Dom.IElement> LinksRow() =>
            component.FindAll(".devbook-menu__item--file").Where(item => item.TextContent.Contains("Links", StringComparison.Ordinal));
    }

    private static Task FollowAsync(IRenderedComponent<DevbookPane> component, string words) =>
        component.InvokeAsync(() => component.FindAll("[data-testid='review-folder-panel'] button.devbook-ref--action")
            .Single(link => link.TextContent.Trim() == words)
            .Click());

    // --- keys (local ADR 0089 §5) ------------------------------------------------------

    /// <summary>A root review folder named like a section's alias, the sections at
    /// their <c>.devbook/</c> defaults: a remark from the review tab stays on the
    /// review folder's file and never lands on the section's.</summary>
    [Theory]
    [InlineData("design", "brief.md")]
    [InlineData("arc42", "adr/0001-x.md")]
    public void A_remark_in_a_review_folder_named_like_an_alias_stays_on_its_file(string reviewFolder, string selected)
    {
        using var context = AliasPanel(reviewFolder, arc42Path: null, out _, out var annotations);

        var component = RenderIn(context, reviewFolder, selected);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));
        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());

        var reviewPath = $"{reviewFolder}/{selected}";
        component.WaitForAssertion(() => Assert.Equal(reviewPath, Assert.Single(annotations.List("backlog", reviewPath)).ChapterPath));
        Assert.Empty(annotations.List("backlog", $".devbook/{reviewPath}"));
    }

    [Fact]
    public void A_debt_record_in_a_review_folder_named_design_is_its_own()
    {
        using var context = AliasPanel("design", arc42Path: null, out var subjects, out _);

        var component = RenderIn(context, "design", "tdr/0001-x.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");

        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get("backlog", DevbookSubject.Debt("design/tdr/0001-x.md"))?.State));
    }

    /// <summary>The architecture folder at <c>defaults/arc42</c> inside review folder
    /// <c>defaults</c>: from the review tab a record's remark keys as the section's,
    /// under the key the architecture area reads it by.</summary>
    [Fact]
    public void A_section_points_into_the_review_folder()
    {
        // Given: app-defaults lists the review folder defaults, and its architecture section points at defaults/arc42.
        using var context = AliasPanel("defaults", arc42Path: "defaults/arc42", out _, out var annotations, AppDefaults);
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        var component = RenderIn(context, "defaults", "arc42/adr/0001-tokens.md", AppDefaults);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));

        // When: the reader leaves a remark on defaults/arc42/adr/0001-tokens.md in the review folder's tab.
        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());

        // Then: the architecture area, open on the same record, shows that remark.
        component.WaitForAssertion(() => Assert.Equal(".arc42/adr/0001-tokens.md", Assert.Single(annotations.List(AppDefaults, "defaults/arc42/adr/0001-tokens.md")).ChapterPath));
        var architecture = context.Render<Arc42DevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, AppDefaults)
            .Add(panel => panel.SelectedPath, ".arc42/adr/0001-tokens.md"));
        var remark = Assert.Single(annotations.List(AppDefaults, "defaults/arc42/adr/0001-tokens.md"));
        architecture.WaitForAssertion(() => Assert.Single(architecture.FindAll($"[data-testid='markdown-comment-body-{remark.Id}']")));
    }

    /// <summary>The same layout: a debt record's state set from the review tab is
    /// kept under the record's repository path, which is the path the arc42 panel
    /// reads its state by.</summary>
    [Fact]
    public void A_record_s_state_from_either_tab()
    {
        // Given: app-defaults lists the review folder defaults, and its architecture section points at defaults/arc42.
        using var context = AliasPanel("defaults", arc42Path: "defaults/arc42", out var subjects, out _, AppDefaults);
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        var component = RenderIn(context, "defaults", "arc42/tdr/0001-tokens.md", AppDefaults);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));

        // When: the reader sets the state of the debt record defaults/arc42/tdr/0001-tokens.md in the review folder's tab.
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");

        // Then: the architecture area, open on the same record, draws that state.
        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get(AppDefaults, DevbookSubject.Debt("defaults/arc42/tdr/0001-tokens.md"))?.State));
        var architecture = context.Render<Arc42DevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, AppDefaults)
            .Add(panel => panel.SelectedPath, ".arc42/tdr/0001-tokens.md"));
        architecture.WaitForAssertion(() => Assert.Equal(
            "planned",
            architecture.Find(".file-view__header select[aria-label='Change the debt state'] option[selected]").GetAttribute("value")));
    }

    /// <summary>ADR 0089 §4 adds review folders independently of the sections: a
    /// repository that reads no section still has its review tabs.</summary>
    [Fact]
    public void A_review_tab_shows_when_no_section_is_configured()
    {
        var (gitHub, settings, root) = Repository(sectionEnabled: _ => false);
        var switchedOff = new DevbookScope(gitHub, new DevbookFolderSource(gitHub, settings), Features(root));

        // A source that answers no section list at all, beside the registry's
        // every-section-switched-off: both still offer the review tab.
        var noList = new DevbookScope(gitHub, new StubFolderSource([]) { ReviewFolderPaths = ["defaults"] }, Features(root));

        Assert.Equal([new DevbookArea("review/defaults", "defaults")], switchedOff.VisibleAreas("backlog"));
        Assert.Contains("backlog", switchedOff.DevbookRepositoryAliases());
        Assert.Equal([new DevbookArea("review/defaults", "defaults")], noList.VisibleAreas("backlog"));
    }

    /// <summary>The panel can be drawn again while its window closes, when the window's services can
    /// no longer be asked for anything.</summary>
    [Fact]
    public async Task The_next_file_still_shows_once_the_windows_services_are_gone()
    {
        await using var context = AliasPanel("design", arc42Path: null, out _, out _);
        var window = new ClosingWindow();
        window.Add(context.Services, DevbookChapterFileReader.Disk);
        var component = RenderIn(context, "design", "brief.md");
        component.WaitForAssertion(() => Assert.Contains("The review folder's brief", component.Markup, StringComparison.Ordinal));

        window.Close();
        component.Render(parameters => parameters.Add(panel => panel.SelectedPath, "tdr/0001-x.md"));

        component.WaitForAssertion(() => Assert.Contains("A debt.", component.Markup, StringComparison.Ordinal));
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    // --- fixtures -------------------------------------------------------------------

    private static IRenderedComponent<ReviewFolderDevbookPanel> RenderIn(BunitContext context, string folder, string selected, string alias = "backlog") =>
        context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, alias)
            .Add(panel => panel.Folder, folder)
            .Add(panel => panel.SelectedPath, selected));

    /// <summary>A clone in the devbook layout with every section at its default,
    /// plus one root review folder — or the architecture folder moved to
    /// <paramref name="arc42Path"/> — and an annotation store that canonicalizes
    /// through the folder source, as the app's does.</summary>
    private BunitContext AliasPanel(string reviewFolder, string? arc42Path, out SessionDevbookSubjectStateStore subjects, out SessionDevbookAnnotationStore annotations, string alias = "backlog")
    {
        var temp = new TemporaryDirectory("review-folder-alias-tests");
        _temps.Add(temp);
        var root = temp.Path;

        foreach (var section in new[] { "arc42", "design" })
        {
            Directory.CreateDirectory(Path.Combine(root, ".devbook", section));
            File.WriteAllText(Path.Combine(root, ".devbook", section, "index.md"), "# Section\n");
        }

        Write(root, "design/brief.md", "# Brief\n\nThe review folder's brief, and [its debt](tdr/0001-x.md).\n");
        Write(root, "design/tdr/0001-x.md", "# TDR 0001: X\n\nA debt.\n");
        Write(root, "arc42/adr/0001-x.md", "# ADR 0001: X\n\nA decision.\n");
        Write(root, "docs/arch/tdr/0001-x.md", "# TDR 0001: X\n\nA moved debt.\n");
        Write(root, "defaults/arc42/adr/0001-tokens.md", "# ADR 0001: Tokens\n\nA moved decision.\n");
        Write(root, "defaults/arc42/tdr/0001-tokens.md", "# TDR 0001: Tokens\n\nA moved debt.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText(RegistryLine(alias));
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => arc42Path is not null && folder.Key == ".arc42" ? folder with { Path = arc42Path } : folder)]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);
        Assert.IsType<Ok>(gitHub.AddReviewFolder(alias, reviewFolder).Value);

        var folders = new DevbookFolderSource(gitHub, settings);
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        subjects = new SessionDevbookSubjectStateStore();
        annotations = new SessionDevbookAnnotationStore(folders: folders);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<IAppFeatureSettings>(Features(root));
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<IDevbookSubjectStateStore>(subjects);
        context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);

        return context;
    }

    private static void Write(string root, string relativePath, string text)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static IRenderedComponent<ReviewFolderDevbookPanel> Render(BunitContext context, string selected, string alias = "backlog") =>
        context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, alias)
            .Add(panel => panel.Folder, "defaults")
            .Add(panel => panel.SelectedPath, selected));

    private BunitContext Panel(out SessionDevbookSubjectStateStore subjects, bool archived = false, string alias = "backlog")
    {
        var (gitHub, settings, root) = Repository(archived, alias: alias);
        var folders = new DevbookFolderSource(gitHub, settings);
        var features = Features(root);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        subjects = new SessionDevbookSubjectStateStore();
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<IDevbookSubjectStateStore>(subjects);

        return context;
    }

    private BunitContext Pane(Func<DevbookFolderSetting, bool>? sectionEnabled = null, bool reviewFolder = true)
    {
        var (gitHub, settings, root) = Repository(sectionEnabled: sectionEnabled, reviewFolder: reviewFolder);

        return PaneOn(gitHub, settings, snapshots: null, root);
    }

    /// <summary>The Devbook pane over one device's registry, reading a repository
    /// with no clone from <paramref name="snapshots"/> when one is given.</summary>
    private static BunitContext PaneOn(GitHubSettingsStore gitHub, WorkspaceSettingsStore settings, IDevbookSnapshotCache? snapshots, string root)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(Features(root));
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings, snapshots));
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return context;
    }

    /// <summary>A clone with one section (.design) and the review folder
    /// <c>defaults</c>: a guide, a debt record, a decision record, a dot folder the
    /// menu skips — and a file beside the folder that must stay out of reach.</summary>
    private (GitHubSettingsStore GitHub, WorkspaceSettingsStore Settings, string Root) Repository(bool archived = false, Func<DevbookFolderSetting, bool>? sectionEnabled = null, bool reviewFolder = true, string alias = "backlog")
    {
        sectionEnabled ??= folder => folder.Key is ".design";

        var temp = new TemporaryDirectory("review-folder-devbook-tests");
        _temps.Add(temp);
        var root = temp.Path;

        Directory.CreateDirectory(Path.Combine(root, ".design"));
        File.WriteAllText(Path.Combine(root, ".design", "colors.md"), "# Colors\n\nPalette prose.\n");
        Directory.CreateDirectory(Path.Combine(root, "defaults", "tdr"));
        Directory.CreateDirectory(Path.Combine(root, "defaults", "adr"));
        Directory.CreateDirectory(Path.Combine(root, "defaults", ".hidden"));
        File.WriteAllText(Path.Combine(root, "defaults", "guide.md"), "# Guide\n\nHow the defaults are read.\n");
        Write(root, "defaults/arc42/adr/history/0001-tokens.md", "# ADR 0001: Tokens History\n\nThe first tokens.\n");
        Write(root, "defaults/guides/setup.md", "# Setup\n\nHow the defaults are set up.\n\n## Steps\n\nOne by one.\n");
        Write(root, "defaults/links.md", """
            # Links

            Links of every kind.

            [ADR 1](adr/0001-use-sqlite.md), [Steps](guides/setup.md#steps), [Further down](#further-down),
            [Colours](../.design/colors.md), [Secret](../secret.md), [Outside](../../outside.md),
            [Picture](picture.png), [Script](javascript:alert).

            ## Further down

            The end.
            """);
        File.WriteAllText(Path.Combine(root, "defaults", ".hidden", "skip.md"), "# Skip\n");
        File.WriteAllText(Path.Combine(root, DebtRecord), "# TDR 0001: Sync lag\n\nThe deployed service lags.\n");
        File.WriteAllText(Path.Combine(root, DecisionRecord), "# ADR 0001: Use SQLite\n\nOne file per device.\n");
        File.WriteAllText(Path.Combine(root, "secret.md"), "# Secret\n\nNot for the review folder.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        // A second repository, because the registry keeps one active.
        var (repositories, errors) = GitHubSettings.ParseText(RegistryLine(alias) + "\nJSdotNet/Other");
        Assert.Empty(errors);

        var repository = repositories[0] with
        {
            CloneDirectory = root,
            Archived = archived,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = sectionEnabled(folder) })]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository, repositories[1]]).Value);
        if (reviewFolder) Assert.IsType<Ok>(gitHub.AddReviewFolder(alias, "defaults").Value);

        return (gitHub, settings, root);
    }

    /// <summary>The registry line for <paramref name="alias"/>: JSdotNet/Backlog
    /// for the alias the earlier tests read, and the scenarios' repository by
    /// its own name otherwise.</summary>
    private static string RegistryLine(string alias) =>
        alias == "backlog" ? "JSdotNet/Backlog" : $"{alias} = JSdotNet/{alias}";

    /// <summary>Every switch on — Edit included, so a missing Edit is the panel's
    /// decision — and the status shown.</summary>
    private static AppFeatureSettingsStore Features(string root)
    {
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        _ = features.SetEnabled(DevbookFeatures.Status, true);
        _ = features.SetEnabled(DevbookFeatures.Editing, true);
        return features;
    }

    /// <summary>The snapshot of a repository's default branch, already fetched: the
    /// files are on disk under <paramref name="path"/> and listed by its index, and
    /// every fetch, check and ensure answers with that one snapshot.</summary>
    private sealed class BranchSnapshot : IDevbookSnapshotCache
    {
        private static readonly DevbookSnapshot Snapshot = new("main", "sha-main", DateTimeOffset.UtcNow);

        private readonly string _path;
        private readonly DevbookSnapshotIndex _index;

        public BranchSnapshot(string path, params (string Path, string Text)[] files)
        {
            _path = path;
            var entries = new List<DevbookSnapshotEntry>();
            var directories = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (file, text) in files)
            {
                Write(path, file, text);
                var parts = file.Split('/');
                for (var depth = 1; depth < parts.Length; depth++)
                {
                    var directory = string.Join('/', parts[..depth]);
                    if (directories.Add(directory)) entries.Add(new DevbookSnapshotEntry(directory, "tree", true));
                }

                entries.Add(new DevbookSnapshotEntry(file, "blob", false));
            }

            _index = new DevbookSnapshotIndex(Snapshot, entries, new HashSet<string>(files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase), false);
        }

        public string SnapshotPath(GitHubRepositoryRef repository, string? branch) => _path;

        public DevbookSnapshot? TryRead(GitHubRepositoryRef repository, string? branch) => Snapshot;

        public DevbookSnapshotIndex? TryReadIndex(GitHubRepositoryRef repository, string? branch) => _index;

        public Task<DevbookSnapshotResult> FetchAsync(GitHubRepositoryRef repository, string? branch, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DevbookSnapshotResult(Snapshot, false, false, null));

        public Task<DevbookSnapshotResult> EnsureAsync(GitHubRepositoryRef repository, string? branch, IReadOnlyCollection<string> selection, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DevbookSnapshotResult(Snapshot, false, false, null));

        public Task<DevbookSnapshotResult> CheckAsync(GitHubRepositoryRef repository, string? branch, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DevbookSnapshotResult(Snapshot, false, false, null));
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }
}
