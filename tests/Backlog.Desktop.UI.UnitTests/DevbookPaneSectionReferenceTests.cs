using AngleSharp.Dom;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The three sections a reference could not be followed out of.
/// <para>
/// Domain and arc42 were wired to the pane's selection; Design, Instructions and
/// Technology were not, so a reader in any of them met a reference that either
/// went to their browser or went nowhere at all. Which section a reader happens to
/// be standing in is not a reason for a link to behave differently, so these prove
/// the same landing from each: the pane's own section strip and the chapter behind
/// it move, exactly as they do when the reference is pressed in a domain chapter.
/// </para>
/// <para>
/// Technology has no menu beside it, but a chapter of its own opens in the section
/// all the same, in place of the views and with a way back to them.
/// </para>
/// </summary>
public sealed class DevbookPaneSectionReferenceTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task A_reference_in_a_design_chapter_opens_the_chapter_it_names()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, "design");

        // The chapter's own file view, not the section around it: the panel renders
        // that section the moment it exists and fills it once the folder has been
        // read, so waiting on the section is waiting for nothing.
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='design-chapter-file']")));

        await ClickReferenceAsync(component, ".design/component-libraries.md#materialization");

        component.WaitForAssertion(() => Assert.Contains(
            "Component Libraries",
            component.Find(".devbook-menu__item--active").TextContent,
            StringComparison.OrdinalIgnoreCase));

        // The reference named a heading, so the file opens at it rather than at its
        // top: the file view is the scope the heading is looked for in.
        var reveal = Assert.Single(await WaitForRevealsAsync(component, harness, 1));
        Assert.Equal<object?>(["[data-testid='design-chapter-file']", "Materialization"], reveal.Arguments);
    }

    /// <summary>
    /// A usage picked on an AI tab hands the pane its chapter link, anchor
    /// included, and the pane opens the usage's file at that chapter's heading:
    /// the file view is asked to scroll to it and move focus to it. bUnit applies
    /// the navigation synchronously, so the assertion waits for the chapter's own
    /// file — the reveal is asked for only once the file read lands, never for the
    /// chapter the reader is leaving — and then for the reveal itself, which is a
    /// script call made after that render rather than a render of its own.
    /// </summary>
    [Fact]
    public async Task A_usage_picked_on_an_ai_tab_opens_its_file_at_the_chapter()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, "ai");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='ai-adoption-view']")));

        // The card the reader picks, which carries the usage's chapter link.
        await component.InvokeAsync(() => component.FindAll("[data-testid='adoption-card']")
            .Single(card => card.QuerySelector(".adoption-card__title")?.TextContent.Trim() == "Coding agent")
            .Click());

        component.WaitForAssertion(() => Assert.Equal("01-build.md", component.Find("[data-testid='ai-chapter-file'] .file-view__path").TextContent));
        var reveal = Assert.Single(await WaitForRevealsAsync(component, harness, 1));
        Assert.Equal<object?>(["[data-testid='ai-chapter-file']", "Coding agent"], reveal.Arguments);

        // A re-render of the document view itself does not pull the reader back to
        // the heading after they scrolled away. Counted, so the render is known to
        // have happened before the reveal count is read.
        var view = component.FindComponent<DocumentDevbookView>();
        var renders = view.RenderCount;
        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));
        component.WaitForAssertion(() => Assert.True(view.RenderCount > renders));
        Assert.Single(await RevealsAfterPendingRendersAsync(component, harness));

        // The same usage followed again is a new request, so it is revealed again.
        var link = DevbookChapterLink.From(".ai/01-build.md#coding-agent")!;
        var follow = component.FindComponent<AiDevbookView>().Instance.OnNavigateToChapter;
        await component.InvokeAsync(() => follow.InvokeAsync(link));
        Assert.Equal(2, (await WaitForRevealsAsync(component, harness, 2)).Count);
    }

    /// <summary>A link that names no heading opens its file at the top, as it always
    /// did: nothing is revealed.</summary>
    [Fact]
    public async Task A_link_without_an_anchor_opens_the_file_at_its_top()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, "ai");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='ai-adoption-view']")));

        var follow = component.FindComponent<AiDevbookView>().Instance.OnNavigateToChapter;
        await component.InvokeAsync(() => follow.InvokeAsync(DevbookChapterLink.From(".ai/01-build.md")!));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("01-build.md", component.Find("[data-testid='ai-chapter-file'] .file-view__path").TextContent);
            Assert.Contains("Hands the implementation to the agent", component.Find("[data-testid='ai-chapter-file'] .file-view__body").TextContent, StringComparison.Ordinal);
        });
        Assert.Empty(await RevealsAfterPendingRendersAsync(component, harness));
    }

    /// <summary>Every request the pane made to scroll a document's file view to a
    /// heading, in order — read on the renderer's dispatcher, which records them.</summary>
    private static Task<IReadOnlyList<JSRuntimeInvocation>> RevealsAfterPendingRendersAsync(IRenderedComponent<DevbookPane> component, Harness harness) =>
        component.InvokeAsync(() => (IReadOnlyList<JSRuntimeInvocation>)[.. harness.Context.JSInterop.Invocations["backlogRevealHeading"]]);

    /// <summary>
    /// The reveals, once there are at least <paramref name="count"/> of them.
    /// <para>
    /// Polled rather than asked of <c>WaitForAssertion</c>, which checks again only
    /// when something renders. The view asks for the reveal from
    /// <c>OnAfterRenderAsync</c>, after the render that put the chapter on screen,
    /// and nothing renders after it: under load the check for that render ran
    /// before the call was made, and no later check ever came.
    /// </para>
    /// </summary>
    private static async Task<IReadOnlyList<JSRuntimeInvocation>> WaitForRevealsAsync(IRenderedComponent<DevbookPane> component, Harness harness, int count)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            var reveals = await RevealsAfterPendingRendersAsync(component, harness);
            if (reveals.Count >= count) return reveals;
            if (DateTime.UtcNow > deadline) Assert.Fail($"Expected {count} reveal(s) of a heading, saw {reveals.Count}.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task A_reference_in_an_instruction_file_reaches_the_section_it_names()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, "instructions");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='instructions-document']")));

        // An instruction file's own folder is not a section, and it links into the
        // ones that are — which is the whole reason the panel needed the wiring.
        await ClickReferenceAsync(component, ".design/color-scheme.md");

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-design").GetAttribute("aria-selected")));
    }

    [Fact]
    public async Task A_chapter_a_technology_sits_on_reaches_the_section_it_names()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, "tech");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='technology-inspector']")));

        // A chapter in another folder that a technology sits on is drawn in the
        // inspector's Sits on list as the shared reference control, which the pane
        // follows — never an anchor whose href is the repository path itself.
        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
    }

    [Fact]
    public async Task Open_chapter_in_the_inspector_shows_the_technologys_chapter_at_its_heading()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);

        await PressAsync(component, "technology-inspector-open-chapter");

        ShowsTechnologyChapter(component);
        var reveal = Assert.Single(await WaitForRevealsAsync(component, harness, 1));
        Assert.Equal<object?>(["[data-testid='tech-chapter-file']", ".NET"], reveal.Arguments);
    }

    [Fact]
    public async Task Open_chapter_in_Dependencies_shows_the_technologys_chapter_at_its_heading()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await PressAsync(component, "technology-dependencies-tab");

        await PressAsync(component, "technology-dependencies-open-chapter");

        ShowsTechnologyChapter(component);
        var reveal = Assert.Single(await WaitForRevealsAsync(component, harness, 1));
        Assert.Equal<object?>(["[data-testid='tech-chapter-file']", ".NET"], reveal.Arguments);
    }

    [Fact]
    public async Task The_way_back_from_a_technologys_chapter_keeps_the_view_and_the_selection()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await component.InvokeAsync(() => component.FindComponent<TechnologyOverviewView>().Instance.SelectedIdChanged.InvokeAsync(".tech/shared.md#blazor"));
        await PressAsync(component, "technology-dependencies-tab");
        await PressAsync(component, "technology-dependencies-open-chapter");
        ShowsTechnologyChapter(component);
        Assert.Equal("Back to Technology", component.Find("[data-testid='technology-chapter-back']").TextContent.Trim());

        await PressAsync(component, "technology-chapter-back");

        ShowsTechnologyViews(component);
        Assert.Equal("true", component.Find("[data-testid='technology-dependencies-tab']").GetAttribute("aria-selected"));
        Assert.Contains("Blazor", component.Find("[data-testid='technology-dependencies-selected']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The button that had the focus goes with the chapter.</summary>
    /// <remarks>Rule: .devbook/design/accessibility.md#focus-visibility</remarks>
    [Fact]
    public async Task The_way_back_from_a_technologys_chapter_moves_the_focus_to_the_area()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await PressAsync(component, "technology-inspector-open-chapter");
        ShowsTechnologyChapter(component);

        await PressAsync(component, "technology-chapter-back");

        await Polling.WaitUntilAsync(() => component.InvokeAsync(() =>
            harness.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count == 1));
        ShowsTechnologyViews(component);
    }

    [Fact]
    public async Task A_reference_to_a_technology_from_another_area_opens_its_chapter_at_its_heading()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await ClickTabAsync(component, "ai");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='ai-adoption-view']")));
        await component.InvokeAsync(() => component.FindAll("[data-testid='adoption-card']")
            .Single(card => card.QuerySelector(".adoption-card__title")?.TextContent.Trim() == "Coding agent")
            .Click());
        await WaitForRevealsAsync(component, harness, 1);

        await ClickReferenceAsync(component, ".tech/shared.md#net");

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-tech").GetAttribute("aria-selected")));
        ShowsTechnologyChapter(component);
        var reveals = await WaitForRevealsAsync(component, harness, 2);
        Assert.Equal<object?>(["[data-testid='tech-chapter-file']", ".NET"], reveals[^1].Arguments);
    }

    [Fact]
    public async Task Technology_picked_from_the_strip_lands_in_the_views()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await PressAsync(component, "technology-inspector-open-chapter");
        ShowsTechnologyChapter(component);
        await ClickTabAsync(component, "design");

        await ClickTabAsync(component, "tech");

        ShowsTechnologyViews(component);
    }

    [Fact]
    public async Task A_reference_to_the_technology_folder_lands_in_the_views()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await PressAsync(component, "technology-inspector-open-chapter");
        ShowsTechnologyChapter(component);

        var follow = component.FindComponent<TechnologyDevbookPanel>().Instance.OnNavigateToChapter;
        await component.InvokeAsync(() => follow.InvokeAsync(DevbookChapterLink.ForFolderPath(".devbook/tech/")!));

        ShowsTechnologyViews(component);
    }

    /// <summary>The menu picks a first chapter for every other area when it lands.</summary>
    [Fact]
    public async Task A_menu_load_with_no_chapter_open_leaves_the_technology_views()
    {
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(menu.Task);
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        var renders = component.RenderCount;

        menu.SetResult();

        component.WaitForAssertion(() => Assert.True(component.RenderCount > renders));
        ShowsTechnologyViews(component);
    }

    /// <summary>A reference pressed while the menu loads is held until it lands; going back
    /// is the newer request.</summary>
    [Fact]
    public async Task The_way_back_from_a_technologys_chapter_drops_a_reference_held_for_the_menu()
    {
        await using var harness = CreateHarness(Task.CompletedTask);
        var component = harness.Render();
        await OpenTechnologyAsync(component);
        await PressAsync(component, "technology-inspector-open-chapter");
        ShowsTechnologyChapter(component);
        var listing = harness.Listing!;
        var perLoad = listing.Listings;
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        listing.HoldUntil(menu.Task);
        await component.InvokeAsync(listing.NotifyContentChanged);
        await Polling.WaitUntilAsync(() => Task.FromResult(listing.Listings == perLoad + 1));

        var follow = component.FindComponent<TechnologyDocumentView>().Instance.OnNavigateToChapter;
        await component.InvokeAsync(() => follow.InvokeAsync(DevbookChapterLink.From(".design/color-scheme.md")!));
        await PressAsync(component, "technology-chapter-back");
        ShowsTechnologyViews(component);
        var renders = component.RenderCount;
        menu.SetResult();

        await Polling.WaitUntilAsync(() => Task.FromResult(listing.Listings == 2 * perLoad && component.RenderCount > renders));
        await component.InvokeAsync(() => { });
        Assert.Equal("true", component.Find("#tab-tech").GetAttribute("aria-selected"));
        ShowsTechnologyViews(component);
    }

    private static async Task OpenTechnologyAsync(IRenderedComponent<DevbookPane> component)
    {
        await ClickTabAsync(component, "tech");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='technology-inspector']")));
    }

    /// <summary>Found and pressed in one dispatch, as <see cref="ClickTabAsync"/> is.</summary>
    private static async Task PressAsync(IRenderedComponent<DevbookPane> component, string testId)
    {
        component.WaitForElement($"[data-testid='{testId}']");
        await component.InvokeAsync(() => component.Find($"[data-testid='{testId}']").Click());
    }

    /// <summary>The layer file as written, with the views out of sight.</summary>
    private static void ShowsTechnologyChapter(IRenderedComponent<DevbookPane> component) =>
        component.WaitForAssertion(() =>
        {
            Assert.Equal("shared.md", component.Find("[data-testid='tech-chapter-file'] .file-view__path").TextContent);
            Assert.Contains("The runtime everything is built on.", component.Find("[data-testid='tech-chapter-file'] .file-view__body").TextContent, StringComparison.Ordinal);
            Assert.Empty(component.FindAll("[data-testid='technology-tabs']:not([hidden])"));
        });

    private static void ShowsTechnologyViews(IRenderedComponent<DevbookPane> component) =>
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='technology-tabs']:not([hidden])"));
            Assert.Empty(component.FindAll("[data-testid='tech-devbook-view']"));
        });

    /// <summary>
    /// A panel draws its own content without waiting for the pane's menu — the
    /// Instructions panel opens on its first file and Technology has no menu at
    /// all — so a reference can be on screen, and pressed, before the menu the
    /// pane checks a target against has loaded. It used to be refused then, as a
    /// target the menu had never heard of, and the reader's press went nowhere.
    /// The two tests above lost that race whenever the suite ran under load.
    /// </summary>
    [Fact]
    public async Task A_reference_pressed_before_the_menu_has_loaded_is_followed_once_it_has()
    {
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(menu.Task);

        var component = harness.Render();
        await ClickTabAsync(component, "instructions");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='instructions-document']")));

        await ClickReferenceAsync(component, ".design/color-scheme.md");
        menu.SetResult();

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-design").GetAttribute("aria-selected")));
    }

    /// <summary>
    /// The shell renders on every keystroke and every status line, and hands the
    /// pane its parameters each time. Each of those used to start the menu load
    /// over and drop the one in flight, so a load slower than the renders never
    /// landed and the menu stayed on its skeleton.
    /// </summary>
    [Fact]
    public async Task A_render_while_the_menu_is_loading_does_not_start_the_load_over()
    {
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(menu.Task);

        var component = harness.Render();
        Assert.Equal(1, harness.Listing!.Listings);

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));
        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));
        Assert.Equal(1, harness.Listing.Listings);

        menu.SetResult();
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='tree-loading']"));
            Assert.NotEmpty(component.FindAll(".devbook-menu__item--active"));
        });
    }

    /// <summary>A change says the files moved, so the load in flight is reading
    /// the old ones: the reload it asks for starts whatever is already out.</summary>
    [Fact]
    public async Task A_change_while_the_menu_is_loading_starts_the_load_over()
    {
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(menu.Task);

        var component = harness.Render();
        Assert.Equal(1, harness.Listing!.Listings);

        await component.InvokeAsync(harness.Listing.NotifyContentChanged);
        component.WaitForAssertion(() => Assert.Equal(2, harness.Listing.Listings));
        Assert.Equal([true, false], harness.Listing.Cancelled);

        menu.SetResult();
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='tree-loading']")));
    }

    /// <summary>A walk nobody will read stops with the pane that asked for it.</summary>
    [Fact]
    public async Task Disposing_the_pane_cancels_the_menu_load_still_out()
    {
        var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(menu.Task);
        harness.Render();
        Assert.Equal([false], harness.Listing!.Cancelled);

        await harness.Context.DisposeComponentsAsync();

        Assert.Equal([true], harness.Listing.Cancelled);
        menu.SetResult();
    }

    /// <summary>The scenarios mark the menu and are read after it, so the menu is
    /// drawn while they are still being read.</summary>
    [Fact]
    public async Task The_menu_is_drawn_while_the_scenarios_are_still_being_read()
    {
        var scenarios = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(scenarioLoad: scenarios.Task);

        var component = harness.Render();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='tree-loading']"));
            Assert.NotEmpty(component.FindAll(".devbook-menu__item--active"));
        });
        scenarios.SetResult();
    }

    [Theory]
    [InlineData("design", "design-chapter-file")]
    [InlineData("ai", "ai-chapter-file")]
    [InlineData("instructions", "instructions-document")]
    [InlineData("tech", "technology-inspector")]
    public async Task No_section_leaves_a_reference_as_a_link_out_of_the_app(string section, string readyTestId)
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        await ClickTabAsync(component, section);

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-testid='{readyTestId}']")));

        // An anchor carrying a repository path is a dead link either way it is
        // read: the app's own origin has no `.design` folder to serve, and a
        // `target="_blank"` on one opens a browser window on the same nothing. So
        // there are none left in any section — a reference is a control the pane
        // handles, or it is text.
        Assert.DoesNotContain(
            component.FindAll("a").Select(anchor => anchor.GetAttribute("href")),
            href => href is not null && href.StartsWith('.'));
    }

    /// <summary>
    /// Presses a section tab straight after the pane rendered, while its menu
    /// and its opening section are still loading on the thread pool.
    /// <para>
    /// Find and click in one dispatch, as bUnit advises: those loads land as
    /// renders between a <c>Find</c> on the test thread and the click that
    /// follows, and the strip redraws on each, so the handler the found tab
    /// carried is gone by the time the click reaches the renderer. On the
    /// renderer's own dispatcher nothing renders in between.
    /// </para>
    /// </summary>
    private static Task ClickTabAsync(IRenderedComponent<DevbookPane> component, string section) =>
        component.InvokeAsync(() => component.Find($"#tab-{section}").Click());

    /// <summary>The reference as the reader meets it, found by the path on its
    /// title rather than by position: a chapter holds several, and which one is
    /// pressed is the whole point of the test. A technology's type lens can name
    /// the same chapter again below the inspector's own lists; that second copy is
    /// passed over, so the one found is the list's.</summary>
    private static IElement Reference(IRenderedComponent<DevbookPane> component, string raw) =>
        component.FindAll("button.devbook-ref--action")
            .Where(button => button.Closest("[data-testid='technology-lens']") is null)
            .Single(button => string.Equals(button.GetAttribute("title"), raw, StringComparison.Ordinal));

    /// <summary>Presses a reference, found and clicked in one dispatch for the
    /// reason <see cref="ClickTabAsync"/> is: the menu and the panel are still
    /// landing renders, and a button found on the test thread can have lost its
    /// handler by the time a separate click reaches the renderer.</summary>
    private static Task ClickReferenceAsync(IRenderedComponent<DevbookPane> component, string raw) =>
        component.InvokeAsync(() => Reference(component, raw).Click());

    /// <param name="menuLoad">When given, the pane's menu does not finish loading
    /// until this completes; the panels read their folders as usual.</param>
    /// <param name="scenarioLoad">When given, the scenario catalog does not finish
    /// loading until this completes.</param>
    private Harness CreateHarness(Task? menuLoad = null, Task? scenarioLoad = null)
    {
        var temp = new TemporaryDirectory("backlog-devbook-section-references");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".design"));
        Directory.CreateDirectory(Path.Combine(root, ".ai"));
        Directory.CreateDirectory(Path.Combine(root, ".tech"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42"));
        Directory.CreateDirectory(Path.Combine(root, ".github", "instructions"));

        // The links go in `color-scheme.md`, because that is the chapter the pane
        // opens the section on: the menu reads the design folder in the
        // convention's order, where the colour scheme comes first of these three,
        // and the first selectable node is what gets selected. Both forms the
        // design folder writes — a sibling with an anchor, and a bare sibling.
        File.WriteAllText(Path.Combine(root, ".design", "color-scheme.md"), """
            # Color scheme

            ```meta
            status: accepted
            ```

            Named as a group, see [the component rule](component-libraries.md#materialization),
            and the contrast rules are in [accessibility](accessibility.md).
            """);
        File.WriteAllText(Path.Combine(root, ".design", "component-libraries.md"), "# Component libraries\n\n## Materialization\n\nWhy the library is the product's own.\n");
        File.WriteAllText(Path.Combine(root, ".design", "accessibility.md"), "# Accessibility\n\nThe contrast rules.\n");

        // The adoption record's one outward reference: a `depends-on` into the
        // technology registry, which is the direction the folder's rule allows.
        File.WriteAllText(Path.Combine(root, ".ai", "adoption-map.md"), "# AI adoption map\n\n```meta\nstatus: adopted\ntype: adoption-map\n```\n\nHow the project develops with AI.\n");
        File.WriteAllText(Path.Combine(root, ".ai", "01-build.md"), """
            # Build

            ```meta
            status: adopted
            type: stage
            ```

            ## Coding agent

            ```meta
            status: trial
            type: agent
            stage: [code]
            depends-on: [".tech/shared.md#net"]
            ```

            Hands the implementation to the agent; see [the runtime](../.tech/shared.md#net).
            """);

        File.WriteAllText(Path.Combine(root, ".arc42", "03-context-and-scope.md"), "# Context and scope\n\nThe system in its surroundings.\n");

        // The root document. The layer list itself comes from the folder's
        // committed `_meta/index.json`; with none written here the reader falls
        // back to filename order, which is what this fixture wants anyway.
        // The declared path is covered where the readers live:
        // `TechnologyDevbookTests`, `TechnologyDevbookPanelTests` and
        // `Arc42DevbookTests` each write an index fixture and assert the order
        // it puts the files in.
        File.WriteAllText(Path.Combine(root, ".tech", "technology-graph.md"), """
            # Technology graph

            ```meta
            status: draft
            ```

            Repository technology overview.
            """);

        File.WriteAllText(Path.Combine(root, ".tech", "shared.md"), """
            # Shared Technologies

            ```meta
            status: accepted
            type: layer
            ```

            Shared platform choices.

            ## .NET

            ```meta
            status: accepted
            type: runtime
            depends-on: [".arc42/03-context-and-scope.md"]
            ```

            The runtime everything is built on.

            ## Blazor

            ```meta
            status: accepted
            type: framework
            depends-on: [".tech/shared.md#net"]
            ```

            Draws the screens.
            """);

        File.WriteAllText(Path.Combine(root, ".github", "instructions", "ui-components.instructions.md"), """
            ---
            applyTo: "src/**"
            description: Shared components.
            ---

            # UI components

            The palette is in [the color scheme](.design/color-scheme.md).
            """);

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults()
                .Select(folder => folder with { Enabled = folder.Key is ".design" or ".ai" or ".tech" or ".arc42" or "instructions" })]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        var folders = new DevbookFolderSource(gitHub, settings);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDocumentProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        var listing = menuLoad is null ? null : new HeldListingSource(folders, menuLoad);
        context.Services.AddSingleton(new DevbookMenu(listing is null ? folders : listing));
        if (scenarioLoad is not null)
        {
            context.Services.AddSingleton(new DevbookScenarioStore(new HeldListingSource(folders, Task.CompletedTask, scenarioLoad)));
        }

        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context, repository.Alias) { Listing = listing };
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    /// <summary>Awaited disposal, because the pane renders the editing surface and
    /// that writes its last pending save on the way out.</summary>
    private sealed record Harness(BunitContext Context, string RepositoryAlias) : IAsyncDisposable
    {
        public HeldListingSource? Listing { get; init; }

        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias));

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }

    /// <summary>The folder source as the menu sees it, with every listing held
    /// until <paramref name="release"/> completes. Listing is the one call the menu
    /// awaits, so this holds the menu and nothing else.</summary>
    // Differs from StubFolderSource: wraps another source and holds every listing until released.
    private sealed class HeldListingSource(IDevbookFolderSource inner, Task release, Task? contentRelease = null) : IDevbookFolderSource
    {
        private readonly List<CancellationToken> _listings = [];
        private volatile Task _release = release;

        /// <summary>Holds the listings asked for from now on until
        /// <paramref name="next"/> completes.</summary>
        public void HoldUntil(Task next) => _release = next;

        /// <summary>How many listings were asked for. A held load asks for one and
        /// waits on it, so while held this counts the loads started.</summary>
        public int Listings
        {
            get
            {
                lock (_listings) return _listings.Count;
            }
        }

        /// <summary>Whether each listing asked for, in order, has been cancelled.</summary>
        public bool[] Cancelled
        {
            get
            {
                lock (_listings) return [.. _listings.Select(token => token.IsCancellationRequested)];
            }
        }

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public async Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default)
        {
            lock (_listings) _listings.Add(cancellationToken);
            await _release.WaitAsync(cancellationToken);
            return await inner.PrepareListingAsync(key, repositoryAlias, cancellationToken);
        }

        public async Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default)
        {
            if (contentRelease is not null) await contentRelease.WaitAsync(cancellationToken);
            return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
        }

        public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);
    }
}
