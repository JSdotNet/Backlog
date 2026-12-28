using AngleSharp.Dom;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Following a reference in a chapter, from the pane that owns the selection.
/// <para>
/// The view renders the reference and the pane decides what is shown, so neither
/// half proves the feature on its own: a view test can only say the request was
/// made, and a pane test with no view in it has nobody to make one. These render
/// the pane against a folder on disk and press the reference the way a reader
/// does, which is also the shape of the report — the reference looked right and
/// the chapter did not move. The references sit in a Domain file the view opens as
/// written, <c>tasks/notes.md</c>, whose prose draws them as the convention writes
/// them.
/// </para>
/// </summary>
public sealed class DevbookPaneChapterNavigationTests : IDisposable
{
    /// <summary>The Domain file holding the references, which opens as written.</summary>
    private const string NotesPath = ".domain/tasks/notes.md";

    /// <summary>Two references in the prose: one to another chapter of this
    /// section, one to a chapter of another. Both are written the way the
    /// convention writes them, in a code span carrying the repository path.</summary>
    private const string Notes = """
        # Notes

        ```meta
        status: draft
        ```

        Work logging belongs to `.domain/tasks/domain.md#domain-event-aiworklogged`, and the
        system in its surroundings is drawn in `.arc42/03-context-and-scope.md`.
        """;

    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Following_a_reference_to_another_domain_chapter_opens_it()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".domain/tasks/domain.md#domain-event-aiworklogged");

        // The chapter the reference names, shown as the file it is — and the menu
        // beside it marking where the reader now is, because arriving from a
        // reference and arriving from the menu have to leave the same pane.
        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
        Assert.Equal("Domain", component.Find(".devbook-menu__item--active").TextContent.Trim());
    }

    [Fact]
    public async Task Following_a_reference_into_another_section_switches_to_it()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        // The pane opens on Architecture and the request moves it to Domain; the
        // Domain view, drawn hidden beside it, takes the path before the strip turns.
        component.WaitForAssertion(() =>
        {
            Assert.Equal(NotesPath, ChapterPath(component));
            Assert.Equal("true", component.Find("#tab-domain").GetAttribute("aria-selected"));
        });

        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");

        // The section strip follows the reference too. Selecting a chapter of the
        // architecture folder while the Domain tab was still the open one would
        // leave the pane pointing at a chapter it is not showing.
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
        component.WaitForAssertion(() => Assert.Contains("The system in its surroundings", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>
    /// The Architecture section is the architecture surface,
    /// whose design has one left navigation: the pane's chapter menu stands down for
    /// that section, and a reference into it opens the chapter inside the surface.
    /// </summary>
    [Fact]
    public async Task The_architecture_section_has_no_menu_of_the_pane_and_opens_the_chapter_in_the_surface()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() =>
        {
            Assert.Equal(NotesPath, ChapterPath(component));
            Assert.Single(component.FindAll(".devbook-stack__menu-column"));
        });

        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected"));
            Assert.Single(component.FindAll("[data-testid='arc42-surface']"));
            Assert.Contains("The system in its surroundings", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal);
        });
        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        Assert.Single(component.FindAll(".devbook-stack__body--without-menu"));

        // Back on Domain the menu is the pane's again.
        await component.InvokeAsync(() => component.Find("#tab-domain").Click());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__menu-column")));
    }

    /// <summary>
    /// The menu's titles ended in an ellipsis at a fixed 16rem, so the body is the
    /// library's split: the menu the fixed pane at the start, the section beside it,
    /// and between them a separator the reader can drag or step from the keyboard.
    /// </summary>
    [Fact]
    public async Task With_the_menu_the_body_is_a_split_whose_separator_sits_between_the_menu_and_the_section()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__menu-column")));

        var body = component.Find(".devbook-stack__body");
        Assert.Contains("split-pane", body.ClassList);
        Assert.DoesNotContain("devbook-stack__body--without-menu", body.ClassList);
        Assert.Equal("start", body.GetAttribute("data-pane-anchor"));

        // The body's own three children, in the order a reader meets them: the
        // menu, the edge, the section.
        var parts = body.Children.ToList();
        Assert.Equal(3, parts.Count);
        var (start, separator, end) = (parts[0], parts[1], parts[2]);
        Assert.Contains("split-pane__start", start.ClassList);
        Assert.Contains("split-pane__end", end.ClassList);

        Assert.Equal("devbook-menu-split-handle", separator.GetAttribute("data-testid"));
        Assert.Equal("separator", separator.GetAttribute("role"));
        Assert.Equal("Devbook menu width", separator.GetAttribute("aria-label"));
        Assert.Equal("16", separator.GetAttribute("aria-valuenow"));
        Assert.Equal("10", separator.GetAttribute("aria-valuemin"));

        Assert.Contains(start.Children, child => child.ClassList.Contains("devbook-stack__menu-column"));
        Assert.Contains(end.Children, child => child.ClassList.Contains("devbook-stack__section"));
    }

    /// <summary>
    /// The width the reader set is the pane's, not the render's: it survives a
    /// re-render, a chapter picked from the menu and a trip to a section that has
    /// no menu and back.
    /// </summary>
    [Fact]
    public async Task The_menu_width_set_from_the_keyboard_holds_across_renders_and_section_switches()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__menu-column")));

        await component.InvokeAsync(() => MenuSeparator(component).KeyDown(new KeyboardEventArgs { Key = "ArrowRight" }));
        Assert.Equal("18", MenuSeparator(component).GetAttribute("aria-valuenow"));

        component.Render();
        Assert.Equal("18", MenuSeparator(component).GetAttribute("aria-valuenow"));

        await ClickMenuItemAsync(component, "Context Map");
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));
        Assert.Equal("18", MenuSeparator(component).GetAttribute("aria-valuenow"));

        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Empty(component.FindAll(".devbook-stack__menu-column")));
        await component.InvokeAsync(() => component.Find("#tab-domain").Click());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__menu-column")));

        Assert.Equal("18", MenuSeparator(component).GetAttribute("aria-valuenow"));
    }

    /// <summary>The architecture surface's widths are the pane's too: the surface is
    /// unmounted while another section shows, and comes back as the reader left it.</summary>
    [Fact]
    public async Task The_architecture_column_widths_hold_across_a_section_switch()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Equal(("20", "24"), Widths()));

        await component.InvokeAsync(() => Separator("arc42-surface-nav-split-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" }));
        await component.InvokeAsync(() => Separator("arc42-panel-split-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" }));
        Assert.Equal(("22", "26"), Widths());

        await component.InvokeAsync(() => component.Find("#tab-domain").Click());
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='arc42-surface']")));
        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Equal(("22", "26"), Widths()));

        IElement Separator(string testId) => component.Find($"[data-testid='{testId}']");
        (string?, string?) Widths() => (
            Separator("arc42-surface-nav-split-handle").GetAttribute("aria-valuenow"),
            Separator("arc42-panel-split-handle").GetAttribute("aria-valuenow"));
    }

    /// <summary>
    /// A section with no menu keeps the one body: the same split, its start pane
    /// empty and marked so the stylesheet folds it away with the separator, and the
    /// section panels where they were, so the strip built from them stays.
    /// </summary>
    [Fact]
    public async Task Without_the_menu_the_split_holds_the_sections_and_no_menu()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__menu-column")));

        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-stack__body--without-menu")));

        var body = component.Find(".devbook-stack__body");
        Assert.Contains("split-pane", body.ClassList);
        var parts = body.Children.ToList();
        Assert.Empty(parts.Single(part => part.ClassList.Contains("split-pane__start")).Children);
        Assert.Contains(parts.Single(part => part.ClassList.Contains("split-pane__end")).Children, child => child.ClassList.Contains("devbook-stack__section"));
        Assert.Single(component.FindAll("[role='tab']#tab-domain"));
    }

    [Fact]
    public async Task A_reference_to_a_chapter_the_menu_does_not_have_changes_nothing()
    {
        await using var harness = CreateHarness(notes: Notes + "\n\nAnd `.domain/tasks/renamed.md` no longer exists.\n");

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".domain/tasks/renamed.md");

        // A reference is prose, and prose goes stale. Selecting a path with nothing
        // behind it would empty the view, which reads as the pane having broken
        // rather than as the reference having.
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));
    }

    /// <summary>A chapter linking the way the devbook folders actually link: the
    /// author writes the path their own editor resolves, which is relative to the
    /// file they are in and never rooted at the repository.</summary>
    private const string RelativeNotes = """
        # Notes

        ```meta
        status: draft
        ```

        Work is logged against a [task](domain.md#domain-event-aiworklogged),
        the system in its surroundings is drawn in [context and scope](../../.arc42/03-context-and-scope.md),
        and the shape of it is [in the picture](assets/context.png).
        """;

    [Fact]
    public async Task Following_a_relative_reference_opens_the_chapter_it_resolves_to()
    {
        await using var harness = CreateHarness(notes: RelativeNotes);

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".domain/tasks/domain.md#domain-event-aiworklogged");

        // The same landing as the rooted form: the chapter as a file, and the menu
        // marking where the reader now is. It used to be an anchor with
        // target="_blank" on `tasks/domain.md`, which is the reader's browser
        // asking the app's own origin for a repository path.
        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
        Assert.Equal("Domain", component.Find(".devbook-menu__item--active").TextContent.Trim());
    }

    [Fact]
    public async Task Following_a_relative_reference_across_folders_switches_section()
    {
        await using var harness = CreateHarness(notes: RelativeNotes);

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
        component.WaitForAssertion(() => Assert.Contains("The system in its surroundings", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_relative_link_that_is_not_a_chapter_is_not_a_way_out_to_the_browser()
    {
        await using var harness = CreateHarness(notes: RelativeNotes);

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        // An image beside the chapter is not a chapter, and nothing in this pane
        // can open one. The author's words stay because they wrote them; the
        // destination goes, because there was never one to offer.
        component.WaitForAssertion(() => Assert.Contains(
            "in the picture",
            component.Find("[data-testid='domain-view'] span.md-link--inert").TextContent,
            StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='domain-view'] a.md-link"));
    }

    [Fact]
    public async Task A_decision_record_under_the_adr_folder_is_a_chapter_the_pane_opens()
    {
        // The shape of the report: the row went active and the prose did not
        // change. arc42 keeps its decision records a folder down, and a selection
        // the panel's catalog cannot match leaves the chapter already on screen —
        // so the reader sees the chapter they came from under the name of the one
        // they asked for. Nothing has indexed this folder, which is what made the
        // catalog and the menu disagree about what it holds.
        await using var harness = CreateHarness(withDecisionRecords: true);

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");
        WaitForChapter(component, ".arc42/03-context-and-scope.md", "The system in its surroundings");

        await ClickReferenceAsync(component, ".arc42/adr/0004-index.md");

        WaitForChapter(component, ".arc42/adr/0004-index.md", "The index is generated");
    }

    [Fact]
    public async Task A_sibling_reference_inside_a_decision_record_lands_beside_it()
    {
        // A relative link resolves against the chapter holding it, so the base the
        // panel hands the resolver has to be the chapter's own path and no other.
        // Written as `0005-replica.md` from inside `adr/`, the only chapter it can
        // mean is the one next to it — and a base with the area folder counted
        // twice would send it a level deeper than anything on disk, which is a
        // reference that reads correctly and goes nowhere.
        await using var harness = CreateHarness(withDecisionRecords: true);

        var component = harness.Render(new DevbookOpenRequest(NotesPath, 1));
        component.WaitForAssertion(() => Assert.Equal(NotesPath, ChapterPath(component)));

        await ClickReferenceAsync(component, ".arc42/03-context-and-scope.md");
        WaitForChapter(component, ".arc42/03-context-and-scope.md", "The system in its surroundings");

        await ClickReferenceAsync(component, ".arc42/adr/0004-index.md");
        WaitForChapter(component, ".arc42/adr/0004-index.md", "The index is generated");

        // The resolved destination is on the control itself, so a base that named
        // the folder twice fails here — on the reference — rather than later on
        // what the pane did with it.
        await ClickReferenceAsync(component, ".arc42/adr/0005-replica.md");

        WaitForChapter(component, ".arc42/adr/0005-replica.md", "A replica of the store.");
    }

    // --- Asked to open a reference from outside the pane -------------------
    //
    // A task's Devbook reference, pressed in the Tasks pane: the shell hands the pane
    // the reference and a sequence number, and the pane follows each number once.

    [Fact]
    public async Task A_request_from_outside_opens_the_chapter_it_names()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));

        // The devbook layout's spelling, which is how a task stores it, against a
        // repository whose folders sit at the root: the same chapter either way.
        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/domain/tasks/domain.md#domain-event-aiworklogged", 1)));

        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
        Assert.Equal("Domain", component.Find(".devbook-menu__item--active").TextContent.Trim());
    }

    [Fact]
    public async Task A_request_made_while_the_menu_is_loading_is_followed_when_it_lands()
    {
        await using var harness = CreateHarness();

        // Handed in on the first render, which is the render that starts the menu
        // load: the pane opens on the requested chapter rather than its default.
        var component = harness.Render(new DevbookOpenRequest(".domain/tasks/domain.md", 1));

        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
    }

    [Fact]
    public async Task A_request_into_another_section_switches_to_it()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/architecture/03-context-and-scope.md", 1)));

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
        component.WaitForAssertion(() => Assert.Contains("The system in its surroundings", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_same_reference_asked_for_again_opens_it_again()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".domain/tasks/domain.md", 1)));
        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));

        // The reader moves on, inside the pane.
        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));

        // The same chapter pressed again on the task is a new request, and it lands.
        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".domain/tasks/domain.md", 2)));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("#tab-domain").GetAttribute("aria-selected"));
            Assert.Equal(".domain/tasks/domain.md", ChapterPath(component));
        });
    }

    [Fact]
    public async Task A_request_already_followed_does_not_pull_the_reader_back()
    {
        await using var harness = CreateHarness();

        var request = new DevbookOpenRequest(".domain/tasks/domain.md", 7);
        var component = harness.Render(request);
        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));

        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));

        // The shell re-renders for its own reasons and hands the same request back.
        component.Render(parameters => parameters.Add(pane => pane.OpenReference, request));

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
    }

    /// <summary>
    /// The pane reports each request it follows, so the shell can drop it. A request
    /// the shell kept handing on would be followed again by the next pane it mounts
    /// — hiding and reshowing the Devbook pane jumped back to the task's chapter.
    /// Here the holder is the test, and the remount is a second pane over the same
    /// holder.
    /// </summary>
    [Fact]
    public async Task A_followed_request_is_reported_so_a_remounted_pane_does_not_follow_it_again()
    {
        await using var harness = CreateHarness();

        DevbookOpenRequest? held = new(".domain/tasks/domain.md", 3);
        var followed = new List<long>();
        void OnFollowed(long sequence)
        {
            followed.Add(sequence);
            if (held?.Sequence == sequence) held = null;
        }

        var first = harness.Render(held, OnFollowed);
        first.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(first)));

        Assert.Equal([3L], followed);
        Assert.Null(held);

        // The pane goes and comes back, handed whatever the holder has now.
        first.Instance.Dispose();
        var second = harness.Render(held, OnFollowed);

        second.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(second)));
        Assert.Equal([3L], followed);
    }

    [Fact]
    public async Task A_request_for_a_chapter_the_menu_does_not_have_changes_nothing()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".domain/tasks/renamed.md", 1)));

        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));
    }

    /// <summary>
    /// A request naming a heading — a scenario part pressed in an entry's Acceptance
    /// checklist — hands the heading to the panel with the chapter, so the page can
    /// mark and scroll to it. It stays until the reader picks a chapter themselves:
    /// back on the same chapter from the menu, nothing is focused any more.
    /// </summary>
    [Fact]
    public async Task A_request_with_an_anchor_carries_it_to_the_panel_until_the_reader_picks_a_chapter()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/domain/tasks/domain.md#what-the-tasks-context-is", 1)));

        component.WaitForAssertion(() =>
        {
            Assert.Equal(".domain/tasks/domain.md", ChapterPath(component));
            Assert.Equal("what-the-tasks-context-is", component.FindComponent<DomainView>().Instance.Focus?.Anchor);
        });
        var first = component.FindComponent<DomainView>().Instance.Focus!.Sequence;

        // The same part asked for again is a new request: a new sequence, so the
        // page scrolls to it again.
        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/domain/tasks/domain.md#what-the-tasks-context-is", 2)));
        component.WaitForAssertion(() => Assert.True((component.FindComponent<DomainView>().Instance.Focus?.Sequence ?? 0) > first));

        // The reader picks another chapter, then comes back to this one: the
        // focus was the request's, not the chapter's.
        await ClickMenuItemAsync(component, "Context Map");
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));
        Assert.Null(component.FindComponent<DomainView>().Instance.Focus?.Anchor);

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/domain/tasks/domain.md", 3)));
        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
        Assert.Null(component.FindComponent<DomainView>().Instance.Focus?.Anchor);
    }

    /// <summary>
    /// A request naming a heading in a chapter that is not a scenario page — an
    /// arc42 file's Quality goals, followed out of the atlas — asks the script to
    /// bring that heading into view once the chapter is on screen, in the section
    /// the chapter is read in. Once per request: the renders after it do not pull
    /// the reader back, the same heading asked for again is scrolled to again, and
    /// a request naming no heading asks for nothing.
    /// </summary>
    [Fact]
    public async Task A_request_with_an_anchor_into_an_arc42_chapter_brings_the_heading_into_view()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(".domain/context-map.md", ChapterPath(component)));
        Assert.Empty(RevealedHeadings(harness));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/architecture/03-context-and-scope.md#quality-goals", 1)));

        WaitForChapter(component, ".arc42/03-context-and-scope.md", "The system in its surroundings");
        component.WaitForAssertion(() => Assert.Equal(["quality-goals"], RevealedHeadings(harness)));
        // The script is told where to look and which file it is: the section on
        // screen — the hidden panels of the other sections come first and hold
        // nothing — and a path the file view on screen ends with.
        var asked = Assert.Single(harness.Context.RecordedCalls(DevbookPane.RevealHeadingFunction));
        Assert.Equal(DevbookPane.RevealHeadingScope, asked.Arguments[0]);
        var reading = component.Find(DevbookPane.RevealHeadingScope);
        var shownPath = reading.QuerySelector("[data-testid='arc42-chapter-file'] .file-view__path")?.TextContent;
        Assert.NotNull(shownPath);
        var expectedPath = Assert.IsType<string>(asked.Arguments[2]);
        Assert.True(
            shownPath == expectedPath || shownPath.EndsWith("/" + expectedPath, StringComparison.OrdinalIgnoreCase),
            $"The script would look for '{expectedPath}' in a reading showing '{shownPath}'.");

        // The renders that follow — a keystroke beside the pane — ask nothing more.
        component.Render();
        Assert.Single(RevealedHeadings(harness));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/architecture/03-context-and-scope.md#quality-goals", 2)));
        component.WaitForAssertion(() => Assert.Equal(["quality-goals", "quality-goals"], RevealedHeadings(harness)));

        component.Render(parameters => parameters
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(".devbook/architecture/03-context-and-scope.md", 3)));
        WaitForChapter(component, ".arc42/03-context-and-scope.md", "The system in its surroundings");
        component.Render();
        Assert.Equal(2, RevealedHeadings(harness).Count);
    }

    private static List<string?> RevealedHeadings(Harness harness) =>
        [.. harness.Context.RecordedCalls(DevbookPane.RevealHeadingFunction)
            .Select(invocation => invocation.Arguments[1] as string)];

    /// <summary>A section switched to and back is the reader's own pick too.</summary>
    [Fact]
    public async Task Switching_section_drops_the_focused_anchor()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(new DevbookOpenRequest(".domain/tasks/domain.md#what-the-tasks-context-is", 1));
        component.WaitForAssertion(() => Assert.Equal("what-the-tasks-context-is", component.FindComponent<DomainView>().Instance.Focus?.Anchor));

        await component.InvokeAsync(() => component.Find("#tab-arc42").Click());
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
        await component.InvokeAsync(() => component.Find("#tab-domain").Click());

        component.WaitForAssertion(() => Assert.Equal(".domain/tasks/domain.md", ChapterPath(component)));
        Assert.Null(component.FindComponent<DomainView>().Instance.Focus?.Anchor);
    }

    /// <summary>A part asked for in one repository is that repository's: switched to
    /// a fork with a page at the same path, the pane opens its start page and focuses
    /// nothing there.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task A_focused_part_does_not_follow_the_pane_into_another_repository()
    {
        await using var harness = CreateHarness(withFork: true);
        Assert.NotNull(harness.ForkAlias);

        var component = harness.Render(new DevbookOpenRequest(".domain/tasks/domain.md#what-the-tasks-context-is", 1));
        component.WaitForAssertion(() => Assert.Equal("what-the-tasks-context-is", component.FindComponent<DomainView>().Instance.Focus?.Anchor));

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.ForkAlias));

        component.WaitForAssertion(() =>
        {
            Assert.Equal(".domain/context-map.md", ChapterPath(component));
            Assert.Equal(harness.ForkAlias, component.FindComponent<DomainView>().Instance.RepositoryAlias);
            Assert.Null(component.FindComponent<DomainView>().Instance.Focus);
        });
    }

    /// <summary>The AI section's Devbook tab names adopted folders, not chapters:
    /// following one opens that section's tab, as pressing it in the strip would,
    /// and a folder this repository has turned off changes nothing.</summary>
    [Fact]
    public async Task Following_a_folder_opens_its_section()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(OpenDomainPath(component)));
        var follow = component.FindComponent<DomainView>().Instance.OnNavigateToChapter;

        await component.InvokeAsync(() => follow.InvokeAsync(DevbookChapterLink.ForFolder("design")!));
        Assert.Equal("true", component.Find("#tab-domain").GetAttribute("aria-selected"));

        await component.InvokeAsync(() => follow.InvokeAsync(DevbookChapterLink.ForFolder("arc42")!));
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));
        WaitForChapter(component, ".arc42/03-context-and-scope.md", "The system in its surroundings");
    }

    /// <summary>The edge between the menu and the section, by the test id the
    /// pane gives it.</summary>
    private static IElement MenuSeparator(IRenderedComponent<DevbookPane> component) =>
        component.Find("[data-testid='devbook-menu-split-handle']");

    /// <summary>Presses a menu item once the menu drawing it is on screen: the menu
    /// column is drawn before the menu is read off disk, so the item is waited for,
    /// then found and clicked in one dispatch so a render in between cannot retire it.</summary>
    private static async Task ClickMenuItemAsync(IRenderedComponent<DevbookPane> component, string label)
    {
        component.WaitForAssertion(() => MenuItem(component, label));
        await component.InvokeAsync(() => MenuItem(component, label).Click());
    }

    private static IElement MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .Single(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    /// <summary>The Domain chapter the pane has open, as the document path the
    /// requests name it by: <c>.domain/</c> and the menu path the view was handed.</summary>
    private static string? ChapterPath(IRenderedComponent<DevbookPane> component) =>
        OpenDomainPath(component) is { } path ? ".domain/" + path : null;

    /// <summary>The menu path the Domain view is showing; null while no Domain view
    /// is drawn or it has nothing selected.</summary>
    private static string? OpenDomainPath(IRenderedComponent<DevbookPane> component) =>
        component.FindComponents<DomainView>().SingleOrDefault()?.Instance.SelectedPath is { Length: > 0 } path
            ? path.Replace('\\', '/').TrimStart('/')
            : null;

    /// <summary>The chapter the arc42 panel is showing, waited for as one thing.
    /// The file view's path is set from the selection and its body is read off disk
    /// after it, so a check on the path alone passes while the prose underneath is
    /// still the chapter the reader came from — which is the very confusion these
    /// tests are about.</summary>
    private static void WaitForChapter(IRenderedComponent<DevbookPane> component, string path, string prose) =>
        component.WaitForAssertion(() =>
        {
            Assert.Equal(path, component.Find("[data-testid='arc42-chapter-file'] .file-view__path").TextContent);
            Assert.Contains(prose, component.Find("[data-testid='arc42-chapter-file'] .file-view__body").TextContent, StringComparison.Ordinal);
        });

    /// <summary>The reference as the reader sees it: a control in the prose, found
    /// by the path it carries rather than by its position, because the same chapter
    /// holds several.</summary>
    private static IElement Reference(IRenderedComponent<DevbookPane> component, string raw) =>
        component.FindAll("button.devbook-ref--action")
            .Single(button => string.Equals(button.GetAttribute("title"), raw, StringComparison.Ordinal));

    /// <summary>Presses a reference once the page drawing it is on screen: the
    /// selection lands before the file is read, so the control is waited for, then
    /// found and clicked in one dispatch so a render in between cannot retire it.</summary>
    private static async Task ClickReferenceAsync(IRenderedComponent<DevbookPane> component, string raw)
    {
        component.WaitForAssertion(() => Reference(component, raw));
        await component.InvokeAsync(() => Reference(component, raw).Click());
    }

    private Harness CreateHarness(string? notes = null, bool withDecisionRecords = false, bool withFork = false)
    {
        var root = NewRoot(notes);
        File.WriteAllText(Path.Combine(root, ".arc42", "03-context-and-scope.md"), $"# Context and scope\n\nThe system in its surroundings{(withDecisionRecords ? ", decided in `.arc42/adr/0004-index.md`" : string.Empty)}.\n\n## Quality goals\n\nFast to open.\n");

        if (withDecisionRecords)
        {
            // Nothing indexes this folder, which is the state of a fresh clone and
            // of every machine that has not built the database yet. The decision
            // records still have to be reachable, and a sibling link inside one
            // still has to land beside it.
            Directory.CreateDirectory(Path.Combine(root, ".arc42", "adr"));
            File.WriteAllText(Path.Combine(root, ".arc42", "adr", "0004-index.md"), "# ADR 0004: The index\n\nThe index is generated, as [ADR 0005](0005-replica.md) assumes.\n");
            File.WriteAllText(Path.Combine(root, ".arc42", "adr", "0005-replica.md"), "# ADR 0005: The replica\n\nA replica of the store.\n");
        }

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText(withFork ? "JSdotNet/Backlog\nfork = someone/Backlog" : "JSdotNet/Backlog");
        Assert.Empty(errors);

        // Two sections and no more, so the test is not also a test of the folders
        // this machine happens to have. A fork, where asked for, is a second clone
        // with the same chapters at the same paths.
        List<DevbookFolderSetting> folders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" or ".arc42" })];
        var configured = repositories
            .Select((entry, index) => entry with { CloneDirectory = index == 0 ? root : NewRoot(notes), DevbookFolders = folders })
            .ToList();
        var repository = configured[0];
        Assert.IsType<Ok>(gitHub.SetRepositories(configured).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<C4DevbookStore>();

        // Nothing here has ever been committed, which is the honest answer for a
        // temp folder and keeps the compare control out of the way.
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context, repository.Alias, configured.Count > 1 ? configured[1].Alias : null);
    }

    /// <summary>A clone with the Domain and arc42 chapters every test here reads.</summary>
    private string NewRoot(string? notes)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-navigation");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42"));

        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts and what joins them.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "notes.md"), notes ?? Notes);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), "# Domain\n\n```meta\nstatus: draft\n```\n\nWhat the tasks context is.\n");
        return root;
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias, string? ForkAlias = null) : IAsyncDisposable
    {
        /// <summary>The pane, on the chapter <paramref name="open"/> names, or on
        /// Domain — the section these tests read — when it names none.</summary>
        public IRenderedComponent<DevbookPane> Render(DevbookOpenRequest? open = null, Action<long>? followed = null)
        {
            var pane = Context.Render<DevbookPane>(parameters =>
            {
                parameters
                    .Add(pane => pane.RepositoryAlias, RepositoryAlias)
                    .Add(pane => pane.OpenReference, open);
                if (followed is not null) parameters.Add(pane => pane.OnOpenReferenceFollowed, followed);
            });
            return open is null ? pane.OpenSection("domain") : pane;
        }

        /// <summary>Awaited disposal, because the pane renders the editing surface
        /// and that writes its last pending save on the way out — see the same note
        /// on the panel's own harness.</summary>
        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
