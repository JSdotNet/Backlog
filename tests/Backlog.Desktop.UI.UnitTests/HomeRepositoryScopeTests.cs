using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.Modules.Capture.Extensions;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using AngleSharp.Dom;

using Backlog.Modules.Insights.UI;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Sessions.UI;
using Backlog.Modules.Work.UI.Tasks;
using Bunit;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components.Sections;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Backlog.Modules.Capture.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The repository identity mark on the header's scope filter, and the header control
/// that decides whether the mark is drawn at all.
/// <para>
/// Classes rather than colours, because the shell says <em>which</em> repository a chip
/// is for and the stylesheet says which hue that is. What matters here is that the
/// shell reads the same answer the entry list and the roadmap read — which is the whole
/// reason the choice lives in Settings rather than on any one of them.
/// </para>
/// <para>
/// Every test that expects a mark turns the visualization on first, because off is what
/// a fresh workspace gets. That is not scaffolding around an awkward default — it is the
/// feature: the marks are an opt-in layer, so a test that wants one has to say so.
/// </para>
/// </summary>
public sealed class HomeRepositoryScopeTests
{
    /// <summary>
    /// The header carries no wordmark: the scope chips sit in the navigation row,
    /// after the views they filter (interaction-guidelines.md#shell-header).
    /// <para>
    /// It used to open with a "Backlog" wordmark. The window border carries the name,
    /// so the wordmark was the app saying twice which app you were in and spending
    /// the width of the word on it — and it left the shell owning an <c>h1</c> that
    /// was chrome rather than the page's title, which is a heading every other screen
    /// supplies for itself.
    /// </para>
    /// </summary>
    [Fact]
    public void The_header_carries_no_wordmark()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Assert.Empty(component.FindAll(".app-header h1"));

        // And the scope is still there, in the navigation row.
        Assert.NotNull(component.Find(".app-header__nav [aria-label='Repository scope']"));
    }

    /// <summary>
    /// The scope is a fused group, because a fused group is what this header draws
    /// where several options can be on at once — and with Ctrl held, several
    /// repositories can. It is the shared ButtonGroup rather than a div wearing the
    /// group role, so the role and the label are the component's, and it wears the
    /// same <c>header-group</c> shape the sections strip does. The chips inside keep
    /// their chip classes: the active fill, the identity edge and the anchor mark all
    /// key on those, and they are exactly what a fused chip must not lose.
    /// </summary>
    [Fact]
    public void The_scope_is_a_fused_group_of_chips()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var group = component.Find(".app-header__nav [aria-label='Repository scope']");

        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Contains("btn-group", group.ClassList);
        Assert.Contains("header-group", group.ClassList);
        Assert.DoesNotContain("header-group--loose", group.ClassList);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");
        Assert.All(chips, chip =>
        {
            // A direct child, because the fused hairlines key on `> .chip + .chip`.
            Assert.Equal("Repository scope", chip.ParentElement?.GetAttribute("aria-label"));
            Assert.Contains("chip", chip.ClassList);
            Assert.Contains("chip--scope", chip.ClassList);
        });
    }

    [Fact]
    public void Each_scope_chip_carries_its_repositorys_mark()
    {
        using var harness = CreateHarness(ShowingColours);
        var component = Render(harness);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");

        // Position, because neither repository has been given a colour of its own.
        Assert.Contains("repo-mark--1", chips[0].ClassName);
        Assert.Contains("repo-mark--2", chips[1].ClassName);
    }

    [Fact]
    public void A_chosen_colour_reaches_the_chip()
    {
        using var harness = CreateHarness(settings =>
        {
            ShowingColours(settings);
            Assert.IsType<Ok>(settings.SetRepositoryColour("backlog", 5).Value);
        });
        var component = Render(harness);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");

        Assert.Contains("repo-mark--5", chips[0].ClassName);
    }

    [Fact]
    public void The_mark_is_never_the_only_thing_saying_which_repository()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");

        // .devbook/design/color-scheme.md#band-identity-tokens requires it: the alias is written
        // on the chip, so a reader who never sees a hue loses nothing.
        Assert.Equal("backlog", chips[0].TextContent.Trim());
        Assert.Equal("docs", chips[1].TextContent.Trim());
    }

    [Fact]
    public void Selecting_a_chip_keeps_its_mark()
    {
        using var harness = CreateHarness(ShowingColours);
        var component = Render(harness);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");
        chips[0].Click();

        // The mark is identity and the fill is selection. They are two different facts
        // and the chip has to be able to carry both at once, which is why the identity
        // rule is an edge rather than a surface.
        component.WaitForAssertion(() =>
        {
            var selected = component.FindAll("[data-testid='repository-filter-option']")[0];
            Assert.Contains("chip--active", selected.ClassName);
            Assert.Contains("repo-mark--1", selected.ClassName);
        });
    }

    // --- More than one repository at once ----------------------------------------
    //
    // A plain press is the single select the strip always had. With Ctrl (Cmd on a
    // Mac) held it adds or removes one, and the first one taken is the anchor — the
    // repository the Devbook pane reads, since the pane can read one and not
    // several. The anchor is marked only once there is a second chip for it to be
    // distinct from; with one chip pressed the markup is what it was before.

    [Fact]
    public void A_plain_press_scopes_to_one_repository_and_a_second_plain_press_replaces_it()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        Assert.Equal(["backlog"], state.SelectedRepositoryAliases);

        Chips(component)[1].Click();
        Assert.Equal(["docs"], state.SelectedRepositoryAliases);

        // And pressing the one that is alone in the scope clears it, as it always did.
        Chips(component)[1].Click();
        Assert.Empty(state.SelectedRepositoryAliases);
    }

    [Fact]
    public void A_modified_press_adds_a_repository_beside_the_first()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal(["backlog", "docs"], state.SelectedRepositoryAliases);
        component.WaitForAssertion(() =>
            Assert.All(Chips(component), chip => Assert.Equal("true", chip.GetAttribute("aria-pressed"))));
    }

    [Fact]
    public void Cmd_counts_as_the_modifier_too()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        Chips(component)[1].Click(new MouseEventArgs { MetaKey = true });

        Assert.Equal(["backlog", "docs"], state.SelectedRepositoryAliases);
    }

    [Fact]
    public void A_modified_press_on_a_scoped_chip_takes_it_back_out()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal(["backlog"], state.SelectedRepositoryAliases);
    }

    [Fact]
    public void The_knowledge_pane_follows_the_anchor_not_the_latest_press()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[1].Click();

        // The Devbook takes the screen over the list. It keeps the scope the list
        // goes back to, so a second repository still has somewhere to be.
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-surface']"));
            Assert.Equal("docs", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
        });

        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        // Two repositories in the scope, and the Devbook still reading the first one
        // taken: adding a repository must not move the knowledge the reader was
        // already reading.
        component.WaitForAssertion(() =>
        {
            Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);
            Assert.Equal("docs", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
        });

        // And the list it returns to has both.
        component.Find("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']"));
            Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);
        });
    }

    /// <summary>
    /// One repository scope for the whole screen. The dashboard used to carry a
    /// second select for the same question; it reads the header's scope now — the
    /// whole of it, in the order taken — and a cleared scope reads as every
    /// repository.
    /// </summary>
    [Fact]
    public void The_dashboard_follows_the_whole_header_scope()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForElement("[data-testid='insights-toggle-button']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='dashboard-panel']"));
            Assert.Equal(["docs", "backlog"], component.FindComponent<InsightsPane>().Instance.RepositoryAliases);
        });

        // The chips stay live on the dashboard, and a press there reaches it.
        Chips(component)[0].Click();
        component.WaitForAssertion(() =>
            Assert.Equal(["backlog"], component.FindComponent<InsightsPane>().Instance.RepositoryAliases));

        // Cleared: an empty scope, which the pane reads as all repositories.
        Chips(component)[0].Click();
        component.WaitForAssertion(() =>
            Assert.Empty(component.FindComponent<InsightsPane>().Instance.RepositoryAliases));
    }

    /// <summary>
    /// The dashboard shows several repositories at once, so the modifier counts on
    /// it the way it does on the task list — and the tooltip offers it.
    /// </summary>
    [Fact]
    public void On_the_dashboard_a_modified_press_adds_a_repository()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        component.WaitForElement("[data-testid='insights-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='dashboard-panel']")));

        Assert.Contains("Ctrl+click", Chips(component)[1].GetAttribute("title"), StringComparison.Ordinal);

        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal(["backlog", "docs"], state.SelectedRepositoryAliases);
    }

    /// <summary>
    /// Tools shows no repository at all, so leaving the dashboard for it narrows the
    /// scope to its anchor — the same drop the scope makes when the task list closes
    /// — and a chip there is a single select.
    /// </summary>
    [Fact]
    public void Leaving_for_tools_narrows_the_scope_to_its_anchor()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });
        Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);

        component.WaitForElement("[data-testid='tools-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='tools-surface']")));

        Assert.Equal(["docs"], state.SelectedRepositoryAliases);
        Assert.DoesNotContain("Ctrl+click", Chips(component)[0].GetAttribute("title"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The session list takes the same scope, and the shell hands it the lookup that
    /// turns a session's recorded repository — an <c>owner/name</c>, or an alias
    /// that arrived on the wire — into the alias the scope is written in.
    /// </summary>
    [Fact]
    public void The_sessions_list_is_handed_the_scope_and_the_alias_lookup()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component)[0].Click();

        component.WaitForElement("[data-testid='sessions-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='sessions-panel']")));

        var pane = component.FindComponent<SessionsPane>().Instance;
        Assert.Equal(["backlog"], pane.RepositoryScope);

        var aliasFor = pane.RepositoryAlias;
        Assert.NotNull(aliasFor);
        Assert.Equal("backlog", aliasFor("JSdotNet/Backlog"));
        Assert.Equal("backlog", aliasFor("backlog"));
        Assert.Null(aliasFor("Someone/Else"));
        Assert.Null(aliasFor(null));

        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForAssertion(() =>
            Assert.Equal(["backlog", "docs"], component.FindComponent<SessionsPane>().Instance.RepositoryScope));
    }

    /// <summary>
    /// The notification centre lists by the whole header scope, so opening it keeps a
    /// plural scope rather than narrowing it to the anchor, a modified press there adds a
    /// repository, and the centre is handed the scope as it changes.
    /// </summary>
    [Fact]
    public void The_notification_centre_keeps_and_follows_the_whole_header_scope()
    {
        using var harness = CreateHarness();
        var features = (AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>();
        _ = features.SetEnabled(NotificationsFeatures.Notifications, true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForElement("[data-testid='notifications-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='notification-centre']")));

        Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);
        Assert.Equal(["docs", "backlog"], component.FindComponent<NotificationCentrePane>().Instance.RepositoryScope);
        Assert.Contains("Ctrl+click", Chips(component)[0].GetAttribute("title"), StringComparison.Ordinal);

        Chips(component)[0].Click();
        component.WaitForAssertion(() =>
            Assert.Equal(["backlog"], component.FindComponent<NotificationCentrePane>().Instance.RepositoryScope));
    }

    /// <summary>The notification centre draws no close of its own
    /// (interaction-guidelines.md#shell-header, "A surface draws no close of its
    /// own"): its option pressed again is the way back to the workspace.</summary>
    [Fact]
    public void The_notification_centre_draws_no_close_and_its_option_pressed_again_returns_to_the_workspace()
    {
        using var harness = CreateHarness();
        var features = (AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>();
        _ = features.SetEnabled(NotificationsFeatures.Notifications, true);
        var component = Render(harness);

        component.WaitForElement("[data-testid='notifications-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='notifications-surface'] [data-testid='notification-centre']")));

        Assert.Empty(component.FindAll("[data-testid='notification-centre-close']"));
        Assert.Empty(component.FindAll("[data-testid='notifications-surface'] [aria-label='Close notifications']"));

        component.Find("[data-testid='notifications-toggle-button']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='notifications-surface']"));
            Assert.NotEmpty(component.FindAll("[data-testid='workspace']"));
        });
    }

    [Fact]
    public void The_anchor_is_marked_only_once_there_is_a_second_chip_to_tell_it_from()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component)[1].Click();

        // One chip pressed: nothing to be the anchor of, so no mark — the markup
        // stays what it was before the strip could hold two.
        component.WaitForAssertion(() =>
        {
            var chips = Chips(component);
            Assert.All(chips, chip => Assert.Null(chip.GetAttribute("aria-current")));
            Assert.All(chips, chip => Assert.DoesNotContain("chip--anchor", chip.ClassName));
        });

        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForAssertion(() =>
        {
            var chips = Chips(component);
            Assert.Equal("true", chips[1].GetAttribute("aria-current"));
            Assert.Contains("chip--anchor", chips[1].ClassName);
            Assert.Null(chips[0].GetAttribute("aria-current"));
            Assert.DoesNotContain("chip--anchor", chips[0].ClassName);
        });
    }

    [Fact]
    public void Removing_the_anchor_hands_the_mark_to_the_next_repository()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal(["backlog"], state.SelectedRepositoryAliases);
        Assert.Equal("backlog", state.AnchorRepositoryAlias);
    }

    [Fact]
    public void The_chip_says_how_to_add_one()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var chips = Chips(component);

        // The modifier is the one thing about the strip nothing on screen shows, so
        // the chip's own tooltip is where it is written down.
        Assert.Contains("Ctrl+click", chips[0].GetAttribute("title"));
    }

    // --- Several only while the list is on screen ------------------------------------
    //
    // More than one repository is a list affordance: the backlog list is the only
    // view that can show several. So the scope holds several only while Tasks is on
    // screen — switching to the Roadmap view, which takes the list's place, narrows
    // the scope to the anchor, and without the list a modified press is an ordinary
    // press.

    /// <summary>Requirement "The scope narrows to one on the roadmap and Tools",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public void Opening_the_roadmap()
    {
        // Given two repositories in the scope on the Tasks view, docs chosen first
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });
        Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);

        // When the person opens the roadmap
        GoToTheRoadmap(component);

        // Then the scope holds the first repository chosen — the anchor, not the latest
        component.WaitForAssertion(() => Assert.Equal(["docs"], state.SelectedRepositoryAliases));
    }

    [Fact]
    public void Without_the_list_a_modified_press_is_an_ordinary_press()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        GoToTheRoadmap(component);

        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        // Waited for rather than read straight off, the way every other press in this
        // file is: going to Devbook leaves the pane's own load draining through the
        // renderer, and a press dispatched while it does lands a batch later. The
        // assertion is the same one; what changes is that it stops racing the drain.
        // Going to the roadmap leaves its plan read draining the same way.
        component.WaitForAssertion(() => Assert.Equal(["docs"], state.SelectedRepositoryAliases));
        Assert.DoesNotContain("Ctrl+click", Chips(component)[0].GetAttribute("title"));
    }

    /// <summary>Presses the Roadmap option in the view switch, which puts the
    /// roadmap where the list was.</summary>
    private static void GoToTheRoadmap(IRenderedComponent<Home> component)
    {
        component.WaitForElement("[data-testid='roadmap-view-option']").Click();
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='roadmap-band']"));
            Assert.Empty(component.FindAll("[data-testid='backlog-pane']"));
        });
    }

    private static IReadOnlyList<IElement> Chips(IRenderedComponent<Home> component) =>
        component.WaitForElements("[data-testid='repository-filter-option']");

    private static IElement BrainChip(IRenderedComponent<Home> component) =>
        component.WaitForElement("[data-testid='brain-scope-option']");

    // --- The Brain ---------------------------------------------------------------------
    //
    // The scope leads with a permanent Brain chip (local ADR 0027): the scope of
    // everything filed against no repository, pressed and remembered as a repository is.

    /// <summary>The Brain chip leads the scope, behind a divider, wearing band 2 as its
    /// identity edge whether or not the Colors switch is on, with its glyph before its
    /// word and no control that removes it.</summary>
    [Fact]
    public void The_brain_chip_leads_the_scope_behind_a_divider_in_band_two()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(@"C:\Brain"));
        var component = Render(harness);
        Chips(component);

        var group = component.Find(".app-header__nav [aria-label='Repository scope']");
        var members = group.Children.ToList();

        Assert.Equal("brain-scope-option", members[0].GetAttribute("data-testid"));
        Assert.Equal("brain-scope-divider", members[1].GetAttribute("data-testid"));
        Assert.Equal("true", members[1].GetAttribute("aria-hidden"));
        Assert.Equal("repository-filter-option", members[2].GetAttribute("data-testid"));

        var brain = BrainChip(component);
        Assert.Contains("chip--scope", brain.ClassList);
        Assert.Contains("repo-mark--2", brain.ClassList);
        Assert.Equal("Brain", brain.TextContent.Trim());
        Assert.NotNull(brain.QuerySelector("svg.brain-icon.chip__icon[aria-hidden='true']"));
        Assert.Empty(brain.QuerySelectorAll("button"));

        // The repositories' hues are off here, and the Brain's edge is drawn anyway.
        Assert.DoesNotContain("repo-mark", Chips(component)[0].ClassName ?? string.Empty);
    }

    /// <summary>With no repository configured the scope still renders, with the Brain
    /// chip alone — and the Colors switch, which has no repository to colour, does not.</summary>
    [Fact]
    public void With_no_repository_configured_the_scope_holds_the_brain_alone()
    {
        using var harness = CreateHarness(repositoriesText: string.Empty);
        var component = Render(harness);

        BrainChip(component);

        Assert.Empty(component.FindAll("[data-testid='repository-filter-option']"));
        Assert.Empty(component.FindAll("[data-testid='brain-scope-divider']"));
        OpenDisplayOptions(component);
        Assert.Empty(Gear(component).FindAll("[data-testid='repository-colours-toggle']"));
        Assert.NotNull(component.Find(".app-header__nav [aria-label='Repository scope']"));
    }

    /// <summary>Until a Brain folder is set the chip reads "Set up your Brain", says in
    /// its tooltip where the folder is set, and still scopes the tasks.</summary>
    [Fact]
    public void Without_a_folder_the_chip_asks_to_be_set_up_and_still_scopes()
    {
        var brain = new FakeBrainSettings(null);
        using var harness = CreateHarness(brain: brain);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Assert.Equal("Set up your Brain", BrainChip(component).TextContent.Trim());
        Assert.Contains("Settings › Storage", BrainChip(component).GetAttribute("title"), StringComparison.Ordinal);

        BrainChip(component).Click();

        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);

        // Setting a folder renames the chip without a restart.
        component.InvokeAsync(() => brain.TrySetBrainFolder(@"C:\Brain"));
        component.WaitForAssertion(() => Assert.Equal("Brain", BrainChip(component).TextContent.Trim()));
    }

    /// <summary>A plain press picks the Brain alone, replacing a repository, and a
    /// second clears the scope; Ctrl adds it beside the repository already pressed,
    /// which stays the anchor.</summary>
    [Fact]
    public void The_brain_chip_presses_as_a_repository_chip_does()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        BrainChip(component).Click();
        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);
        component.WaitForAssertion(() => Assert.Equal("true", BrainChip(component).GetAttribute("aria-pressed")));

        BrainChip(component).Click();
        Assert.Empty(state.SelectedRepositoryAliases);

        Chips(component)[0].Click();
        BrainChip(component).Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal(["backlog", BrainScope.Value], state.SelectedRepositoryAliases);
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", Chips(component)[0].GetAttribute("aria-current"));
            Assert.Null(BrainChip(component).GetAttribute("aria-current"));
        });

        // And the Brain taken first is the anchor, marked as one.
        BrainChip(component).Click();
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        Assert.Equal([BrainScope.Value, "docs"], state.SelectedRepositoryAliases);
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", BrainChip(component).GetAttribute("aria-current"));
            Assert.Contains("chip--anchor", BrainChip(component).ClassList);
        });
    }

    /// <summary>The Brain is written into shell-navigation.json as its reserved empty
    /// value, in its place, and a fresh shell reopens on it — the anchor when it was
    /// first (ADR 0027, §5).</summary>
    [Fact]
    public void The_brain_is_remembered_in_its_place()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var path = ShellNavigationPath(harness.Root);

        BrainChip(component).Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForAssertion(() =>
            Assert.Equal([BrainScope.Value, "backlog"], new ShellNavigationStore(path).RepositoryScope));
    }

    /// <summary>A relabel (local ADR 0060) re-keys the remembered scope, and the
    /// state's own scope follows it only at its next filter. A change the state
    /// announces before then - here selection mode, which filters nothing - writes
    /// the scope as the registry names it now, not the old alias back over the
    /// re-key.</summary>
    [Fact]
    public void A_change_before_the_next_filter_remembers_a_relabelled_repository_by_its_new_alias()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var path = ShellNavigationPath(harness.Root);

        Chips(component)[0].Click();
        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForAssertion(() =>
            Assert.Equal(["backlog", "docs"], new ShellNavigationStore(path).RepositoryScope));

        var (relabelled, errors) = GitHubSettings.ParseText(
            "bl = JSdotNet/Backlog" + Environment.NewLine + "docs = JSdotNet/Docs");
        Assert.Empty(errors);
        Assert.IsType<Ok>(harness.GitHubSettings.SetRepositories([.. relabelled]).Value);

        component.InvokeAsync(() => state.SetSelectionMode(true));

        component.WaitForAssertion(() =>
            Assert.Equal(["bl", "docs"], new ShellNavigationStore(path).RepositoryScope));
    }

    [Fact]
    public void A_remembered_brain_comes_back_as_the_anchor()
    {
        using var harness = CreateHarness(remembered: shell => shell.SetRepositoryScope([BrainScope.Value, "retired", "docs"]));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        component.WaitForAssertion(() =>
        {
            Assert.Equal([BrainScope.Value, "docs"], state.SelectedRepositoryAliases);
            Assert.Equal("true", BrainChip(component).GetAttribute("aria-pressed"));
            Assert.Equal("true", BrainChip(component).GetAttribute("aria-current"));
        });
    }

    // --- Remembered across a restart ---------------------------------------------------
    //
    // The scope is written to shell-navigation.json, anchor first, on every change,
    // and a fresh shell instance hands it back to the state before the list loads. So
    // the Devbook option — which reads the anchor — is there straight after a restart,
    // without a chip pressed to bring it back.

    /// <summary>Nothing pressed is the Brain to the Devbook pane (local ADR 0027 §4),
    /// so the option is there before any chip is: the pane opens on the Brain, its
    /// badge, its folder and its areas.</summary>
    [Fact]
    public void Without_a_remembered_scope_the_devbook_option_offers_the_brain()
    {
        using var temp = new TemporaryDirectory("backlog-repository-scope-tests");
        var brainFolder = temp.Combine("Brain");
        Directory.CreateDirectory(Path.Combine(brainFolder, "projects"));
        File.WriteAllText(Path.Combine(brainFolder, "projects", "plan.md"), "# Plan\n\nThe plan.\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component);
        Assert.Empty(state.SelectedRepositoryAliases);

        component.WaitForElement("[data-testid='devbook-pane-option']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(string.Empty, component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("Brain", component.Find("[data-testid='devbook-brain-badge']").TextContent.Trim());
            Assert.Equal(brainFolder, component.Find("[data-testid='devbook-brain-path']").TextContent.Trim());
            Assert.Contains("Projects", component.FindAll(".devbook-stack__nav-item").Select(tab => tab.TextContent.Trim()));
        });

        // Opening the pane changed what it reads and nothing about the scope.
        Assert.Empty(state.SelectedRepositoryAliases);
    }

    /// <summary>A host that composes no Brain has nothing to show with nothing
    /// pressed, so the option still waits for a chip there.</summary>
    [Fact]
    public void Without_a_brain_composed_the_devbook_option_waits_for_a_chip()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component);

        Assert.Empty(state.SelectedRepositoryAliases);
        Assert.Empty(component.FindAll("[data-testid='devbook-pane-option']"));
    }

    /// <summary>With no folder set the Brain chip still scopes, and the pane on the
    /// Brain asks for a folder rather than throwing or drawing tabs.</summary>
    [Fact]
    public void Without_a_folder_the_pane_on_the_brain_asks_for_one()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        BrainChip(component).Click();
        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);

        component.WaitForElement("[data-testid='devbook-pane-option']").Click();

        component.WaitForAssertion(() =>
        {
            var setUp = component.Find("[data-testid='devbook-brain-set-up']");
            Assert.Equal(BrainSetup.SettingsHref, setUp.GetAttribute("href"));
            Assert.False(setUp.HasAttribute("target"));
            Assert.Empty(component.FindAll(".devbook-stack__nav-item"));

            // With no tabs at all the way back is still the header's option, pressed:
            // the pane draws no close of its own.
            Assert.Equal("true", component.Find("[data-testid='devbook-pane-option']").GetAttribute("aria-pressed"));
            Assert.Empty(component.FindAll("[data-testid='devbook-close']"));
        });

        component.Find("[data-testid='devbook-pane-option']").Click();

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='devbook-surface']")));
    }

    // --- Links that opened the side pane open the Devbook surface ---------------------
    //
    // Local ADR 0022, amendment of 2026-10-15: the task row's Brain badge and an
    // entry's Devbook reference give the Devbook the screen, over the list they were
    // pressed from, which the Devbook option then returns to.

    [Fact]
    public async Task A_task_rows_brain_badge_gives_the_devbook_the_screen_on_the_brain()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<TasksPane>()));
        var tasks = component.FindComponent<TasksPane>();

        await component.InvokeAsync(() =>
            tasks.Instance.OnOpenBrainNote.InvokeAsync(new Backlog.UI.Components.Brain.BrainNoteLink("work/plan.md", "Plan")));

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-surface'] [data-testid='devbook-stack']"));
            Assert.Empty(component.FindAll("[data-testid='backlog-pane']"));
            Assert.Equal(BrainScope.Value, component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("true", component.Find("[data-testid='devbook-pane-option']").GetAttribute("aria-pressed"));
        });
        Assert.Equal(["backlog"], state.SelectedRepositoryAliases);

        component.Find("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='devbook-surface']"));
            Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']"));
        });
    }

    [Fact]
    public async Task An_entrys_devbook_reference_gives_the_devbook_the_screen_on_that_repository()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component)[1].Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<TasksPane>()));
        var tasks = component.FindComponent<TasksPane>();

        await component.InvokeAsync(() =>
            tasks.Instance.OnOpenDevbookReference.InvokeAsync(
                new DevbookReferenceRequest("backlog", ".devbook/arc42/adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md")));

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-surface'] [data-testid='devbook-stack']"));
            Assert.Empty(component.FindAll("[data-testid='backlog-pane']"));
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
        });
    }

    /// <summary>requirements.md#requirement-a-reference-to-a-part-opens-the-journey-there:
    /// the entry's acceptance checklist, drawn from a scripted reference port over a
    /// clone whose journey has three parts, and the Devbook it opens over that clone.</summary>
    [Fact]
    public async Task A_part_from_a_task_s_checklist()
    {
        // Given: a task's acceptance checklist names a journey's third part.
        const string Page = ".devbook/domain/work/scenarios.md";
        using var clone = new TemporaryDirectory("backlog-checklist-part-clone");
        var work = Path.Combine(clone.Path, ".devbook", "domain", "work");
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work, "context.md"), "# Work\n\n```meta\nstatus: draft\nindex: root\ntype: context\n```\n\nWork prose.\n");
        File.WriteAllText(Path.Combine(work, "scenarios.md"),
            "# Scenarios\n\n```meta\ntype: scenarios\n```\n\n## Plan the week\n\n```meta\ntype: scenario\n```\n\nA planner fills the board.\n\n"
            + "### The board is filled\n- **Given** an empty board\n\n### A card is opened\n- **When** I open a card\n\n### The card is moved\n- **When** I move the card\n");
        static Backlog.Modules.Work.Abstractions.Tasks.Services.ScenarioPartEvidence Part(string anchor, string title) =>
            new($"{Page}#{anchor}", Page, "Plan the week", "scenarios", anchor, title, Backlog.Modules.Work.Abstractions.Tasks.Services.ScenarioPartState.NeverRun, null);
        var devbook = new FakeDevbookReferenceResolver().Scenario(
            Page,
            "Plan the week",
            Part("the-board-is-filled", "The board is filled"),
            Part("a-card-is-opened", "A card is opened"),
            Part("the-card-is-moved", "The card is moved"));
        using var harness = CreateHarness(
            configureRepositories: settings => Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone.Path).Value),
            devbookReferences: devbook);
        harness.Context.Services.AddSingleton(sp => new DevbookScenarioStore(sp.GetRequiredService<IDevbookFolderSource>()));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        Chips(component)[0].Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<TasksPane>()));
        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var task = state.Rows[^1];
            state.OnRawTextInput(task, "Plan the week");
            await state.EndEditAsync(task);
            await state.SetDevbookReferencesAsync(task, [Page]);
            await state.SelectAsync(task);
        });
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll("[data-testid='entry-acceptance-part'] button.scenario-checklist__part").Count));

        // When: the reader presses the third part.
        await component.FindAll("[data-testid='entry-acceptance-part'] button.scenario-checklist__part")[2].ClickAsync(new MouseEventArgs());

        // Then: the journey opens with its third part marked and in view.
        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            var marked = Assert.Single(component.FindAll("[data-testid='devbook-scenario-part'][aria-current='true']"));
            Assert.Equal("the-card-is-moved", marked.GetAttribute("data-anchor"));
            Assert.Contains("devbook-scenario-part--focused", marked.ClassList);
        }, TimeSpan.FromSeconds(10));
        component.WaitForAssertion(() => Assert.Equal(
            "[data-testid='devbook-scenario-part'][aria-current='true']",
            Assert.Single(harness.Context.JSInterop.Invocations["backlogRevealRow"]).Arguments[0]));
    }

    /// <summary>requirements.task.md#requirement-pressing-a-part-opens-its-scenarios-file-there:
    /// an open task that lists one part by its own address, the Tasks pane and the
    /// Devbook pane composed together in the desktop shell.</summary>
    [Fact]
    public async Task A_part_the_file_still_has()
    {
        // Given: an open task listing a part, which its scenarios file still has.
        const string Page = ".devbook/domain/work/scenarios.md";
        const string Part = Page + "#a-card-is-opened";
        using var clone = new TemporaryDirectory("backlog-listed-part-clone");
        var work = Path.Combine(clone.Path, ".devbook", "domain", "work");
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work, "context.md"), "# Work\n\n```meta\nstatus: draft\nindex: root\ntype: context\n```\n\nWork prose.\n");
        File.WriteAllText(Path.Combine(work, "scenarios.md"),
            "# Scenarios\n\n```meta\ntype: scenarios\n```\n\n## Plan the week\n\n```meta\ntype: scenario\n```\n\nA planner fills the board.\n\n"
            + "### The board is filled\n- **Given** an empty board\n\n### A card is opened\n- **When** I open a card\n\n### The card is moved\n- **When** I move the card\n");
        var devbook = new FakeDevbookReferenceResolver().Scenario(
            Part,
            "A card is opened",
            new Backlog.Modules.Work.Abstractions.Tasks.Services.ScenarioPartEvidence(
                Part, Page, "Plan the week", "scenarios", "a-card-is-opened", "A card is opened",
                Backlog.Modules.Work.Abstractions.Tasks.Services.ScenarioPartState.NeverRun, null));
        using var harness = CreateHarness(
            configureRepositories: settings => Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone.Path).Value),
            devbookReferences: devbook);
        harness.Context.Services.AddSingleton(sp => new DevbookScenarioStore(sp.GetRequiredService<IDevbookFolderSource>()));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        Chips(component)[0].Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<TasksPane>()));
        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var task = state.Rows[^1];
            state.OnRawTextInput(task, "Open a card");
            await state.EndEditAsync(task);
            await state.SetDevbookReferencesAsync(task, [Part]);
            await state.SelectAsync(task);
        });
        var listed = component.WaitForElement("[data-testid='entry-acceptance-part'] button.scenario-checklist__part");

        // When: the person presses the part.
        await listed.ClickAsync(new MouseEventArgs());

        // Then: the Devbook pane shows its scenarios file with the part marked and in view.
        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            var marked = Assert.Single(component.FindAll("[data-testid='devbook-scenario-part'][aria-current='true']"));
            Assert.Equal("a-card-is-opened", marked.GetAttribute("data-anchor"));
            Assert.Contains("devbook-scenario-part--focused", marked.ClassList);
        }, TimeSpan.FromSeconds(10));
        component.WaitForAssertion(() => Assert.Equal(
            "[data-testid='devbook-scenario-part'][aria-current='true']",
            Assert.Single(harness.Context.JSInterop.Invocations["backlogRevealRow"]).Arguments[0]));
    }

    /// <summary>
    /// An Escape a field inside the Devbook handles stays there: the source field's
    /// Escape clears the field and leaves the Devbook on screen. An Escape on the
    /// surface itself is the way back.
    /// </summary>
    [Fact]
    public async Task An_escape_in_the_devbooks_source_field_does_not_close_the_devbook()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component)[0].Click();
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        var field = component.WaitForElement("[data-testid='devbook-surface'] [data-testid='devbook-source-select'] input");

        await field.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        component.WaitForAssertion(() =>
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-surface'] [data-testid='devbook-stack']")));

        await component.Find("[data-testid='devbook-surface']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='devbook-surface']"));
            Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']"));
        });
    }

    /// <summary>The Brain as the anchor shows the Brain; a repository as the anchor
    /// shows that repository, exactly as before — and either way, with the Brain in
    /// the scope beside a repository, the switch is drawn on the anchor's side.</summary>
    [Fact]
    public void The_pane_follows_the_anchor_and_the_switch_opens_on_its_side()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        BrainChip(component).Click();
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() => Assert.Equal(string.Empty, component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
        Assert.Empty(component.FindAll("[data-testid='devbook-brain-switch']"));

        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForAssertion(() =>
        {
            Assert.Equal(string.Empty, component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("true", component.Find("[data-testid='devbook-brain-switch-brain']").GetAttribute("aria-checked"));
            Assert.Equal("backlog", component.Find("[data-testid='devbook-brain-switch-repository']").TextContent.Trim());
        });

        // A repository pressed alone is the anchor, and the pane reads it.
        Chips(component)[0].Click();
        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Empty(component.FindAll("[data-testid='devbook-brain-switch']"));
            Assert.Empty(component.FindAll("[data-testid='devbook-brain-badge']"));
        });

        // And with the Brain added after it, the switch opens on the repository.
        BrainChip(component).Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("true", component.Find("[data-testid='devbook-brain-switch-repository']").GetAttribute("aria-checked"));
        });
    }

    /// <summary>The switch flips what the pane reads and nothing else: the scope, its
    /// order and the rows it leaves in the list are what they were (requirement
    /// <em>The switch leaves the task filter alone</em>).</summary>
    [Fact]
    public void The_switch_flips_the_pane_and_leaves_the_scope_and_the_rows_alone()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        BrainChip(component).Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForElement("[data-testid='devbook-brain-switch']");

        var scope = state.SelectedRepositoryAliases.ToArray();
        var rows = state.ScopedRows.Select(row => row.Key).ToArray();
        Assert.Equal(["backlog", BrainScope.Value], scope);

        component.Find("[data-testid='devbook-brain-switch-brain']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(string.Empty, component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("true", component.Find("[data-testid='devbook-brain-switch-brain']").GetAttribute("aria-checked"));
        });
        Assert.Equal(scope, state.SelectedRepositoryAliases);
        Assert.Equal(rows, state.ScopedRows.Select(row => row.Key));

        component.Find("[data-testid='devbook-brain-switch-repository']").Click();

        component.WaitForAssertion(() => Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
        Assert.Equal(scope, state.SelectedRepositoryAliases);
    }

    /// <summary>A gold <c>repo:</c> chip in a Brain note opens that repository's
    /// devbook in the pane at the chapter, and leaves the header scope on the Brain
    /// (requirement <em>A repo link opens the repository chapter</em>).</summary>
    [Fact]
    public void Following_a_repo_link_opens_the_repository_chapter_and_keeps_the_scope()
    {
        const string Adr = ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md";
        using var temp = new TemporaryDirectory("backlog-repo-link-brain");
        var brainFolder = temp.Path;
        Directory.CreateDirectory(Path.Combine(brainFolder, "work"));
        File.WriteAllText(Path.Combine(brainFolder, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n");
        File.WriteAllText(Path.Combine(brainFolder, "work", "plan.md"), $"# Plan\n\nSee [the scope decision](repo:backlog/{Adr}).\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        BrainChip(component).Click();
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForElement("[data-testid='brain-repo-link'] button").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Contains("Links run from the Brain into a repository, never back", component.Markup, StringComparison.Ordinal);
        });
        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);
    }

    /// <summary>With the anchor repository and the Brain both pressed and the switch
    /// on the Brain, a chip naming the anchor repository — spelled in another case —
    /// still puts the pane on that repository's chapter: the reader's choice
    /// outranks the switch's.</summary>
    [Fact]
    public void Following_a_repo_link_to_the_anchor_from_the_switch_leaves_the_brain()
    {
        const string Adr = ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md";
        using var temp = new TemporaryDirectory("backlog-repo-link-brain");
        var brainFolder = temp.Path;
        Directory.CreateDirectory(Path.Combine(brainFolder, "work"));
        File.WriteAllText(Path.Combine(brainFolder, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n");
        File.WriteAllText(Path.Combine(brainFolder, "work", "plan.md"), $"# Plan\n\nSee [the scope decision](repo:Backlog/{Adr}).\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        BrainChip(component).Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForElement("[data-testid='devbook-brain-switch-brain']").Click();
        component.WaitForElement("[data-testid='brain-repo-link'] button").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Contains("Links run from the Brain into a repository, never back", component.Markup, StringComparison.Ordinal);
        });
        Assert.Equal(["backlog", BrainScope.Value], state.SelectedRepositoryAliases);
    }

    /// <summary>A followed <c>repo:</c> link holds the pane on the repository only
    /// while the scope it was followed under stands: pressing the Brain chip again,
    /// which empties the scope, brings the Brain back. The empty scope and the Brain
    /// anchor are both the empty anchor, and the link once outlived the press.</summary>
    [Fact]
    public void Leaving_the_brain_scope_after_a_repo_link_brings_the_brain_back() =>
        WithRepoLinkBrain(component =>
        {
            BrainChip(component).Click();
            FollowRepoLink(component);

            BrainChip(component).Click();

            component.WaitForAssertion(() =>
                Assert.Equal(BrainScope.Value, component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
        });

    /// <summary>With nothing pressed the pane reads the Brain; a <c>repo:</c> link
    /// followed from there moves it to the repository, and pressing the Brain chip —
    /// the scope's own way back to the Brain — returns it.</summary>
    [Fact]
    public void Pressing_the_brain_chip_after_a_repo_link_from_an_empty_scope_brings_the_brain_back() =>
        WithRepoLinkBrain(component =>
        {
            FollowRepoLink(component);

            BrainChip(component).Click();

            component.WaitForAssertion(() =>
                Assert.Equal(BrainScope.Value, component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
        });

    /// <summary>A followed link the scope has moved away from is forgotten, not
    /// parked: coming back to the Brain after a repository was pressed shows the
    /// Brain, never the repository the link once opened.</summary>
    [Fact]
    public void A_repo_link_left_behind_by_the_scope_does_not_come_back_with_the_brain() =>
        WithRepoLinkBrain(component =>
        {
            BrainChip(component).Click();
            FollowRepoLink(component);

            Chips(component)[1].Click();
            component.WaitForAssertion(() =>
                Assert.Equal("docs", component.FindComponent<DevbookPane>().Instance.RepositoryAlias));

            BrainChip(component).Click();

            component.WaitForAssertion(() =>
                Assert.Equal(BrainScope.Value, component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
        });

    /// <summary>A shell with a Brain whose one note links into <c>backlog</c>'s
    /// devbook, handed to <paramref name="act"/> and cleaned up after.</summary>
    private void WithRepoLinkBrain(Action<IRenderedComponent<Home>> act)
    {
        const string Adr = ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md";
        using var temp = new TemporaryDirectory("backlog-repo-link-brain");
        var brainFolder = temp.Path;
        Directory.CreateDirectory(Path.Combine(brainFolder, "work"));
        File.WriteAllText(Path.Combine(brainFolder, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n");
        File.WriteAllText(Path.Combine(brainFolder, "work", "plan.md"), $"# Plan\n\nSee [the scope decision](repo:backlog/{Adr}).\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        act(Render(harness));
    }

    /// <summary>Opens the Devbook pane on the Brain and follows the note's gold chip
    /// to <c>backlog</c>.</summary>
    private static void FollowRepoLink(IRenderedComponent<Home> component)
    {
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForElement("[data-testid='brain-repo-link'] button").Click();
        component.WaitForAssertion(() =>
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
    }

    /// <summary>A search result from a repository, opened while the pane shows the
    /// Brain, takes the road a <c>repo:</c> link takes: that repository's devbook at
    /// the chapter, the header scope left on the Brain (requirement <em>A result
    /// opens in its own devbook</em>). The repository's words come from a
    /// scripted search port, so the result row is the pane's own and the reader
    /// presses its button.</summary>
    [Fact]
    public async Task A_repository_chapter_found_on_the_Brain()
    {
        // Given: the pane shows the Brain, and a search lists a chapter of backlog.
        const string Adr = ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md";
        using var temp = new TemporaryDirectory("backlog-search-result-brain");
        var brainFolder = temp.Path;
        Directory.CreateDirectory(Path.Combine(brainFolder, "work"));
        File.WriteAllText(Path.Combine(brainFolder, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n");
        File.WriteAllText(Path.Combine(brainFolder, "work", "plan.md"), "# Plan\n\nToday.\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        harness.Context.Services.AddSingleton<IDevbookSearch>(new OneChapterSearch("backlog", Adr));
        _ = ((AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.Search, true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        BrainChip(component).Click();
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<DevbookPane>()));
        component.WaitForElement("[data-testid='devbook-search-toggle']").Click();
        component.WaitForElement("[data-testid='devbook-search-input'] input").Input("scope");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-source='backlog'] .devbook-search__open")));

        // When
        await component.Find("[data-source='backlog'] .devbook-search__open").ClickAsync(new MouseEventArgs());

        // Then
        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Contains("Links run from the Brain into a repository, never back", component.Markup, StringComparison.Ordinal);
        });
        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);
    }

    /// <summary>A Brain search result, opened while the pane shows the anchor
    /// repository, puts the pane on the Brain at that note and leaves the scope
    /// alone — the Brain need not be in it.</summary>
    [Fact]
    public async Task A_brain_search_result_opened_on_a_repository_opens_the_note_and_keeps_the_scope()
    {
        using var temp = new TemporaryDirectory("backlog-search-result-brain");
        var brainFolder = temp.Path;
        Directory.CreateDirectory(Path.Combine(brainFolder, "work"));
        File.WriteAllText(Path.Combine(brainFolder, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n");
        File.WriteAllText(Path.Combine(brainFolder, "work", "plan.md"), "# Plan\n\nThe note the search found.\n");

        using var harness = CreateHarness(brain: new FakeBrainSettings(brainFolder), composeBrain: true);
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        Chips(component)[0].Click();
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindComponents<DevbookPane>()));
        var pane = component.FindComponent<DevbookPane>();
        var scope = state.SelectedRepositoryAliases.ToList();

        await component.InvokeAsync(() => pane.Instance.OpenSearchResultElsewhere.InvokeAsync(
            new DevbookSearchOpen(DevbookSearchSource.Brain, "work/plan.md")));

        component.WaitForAssertion(() =>
        {
            Assert.Equal(BrainScope.Value, component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Contains("The note the search found.", component.Markup, StringComparison.Ordinal);
        });
        Assert.Equal(scope, state.SelectedRepositoryAliases);
    }

    /// <summary>The switch's choice is the scope's while it stands: any chip press
    /// drops it, and the pane goes back to the anchor.</summary>
    [Fact]
    public void A_scope_change_resets_the_switch_to_the_anchor()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        Chips(component)[0].Click();
        BrainChip(component).Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForElement("[data-testid='devbook-pane-option']").Click();
        component.WaitForElement("[data-testid='devbook-brain-switch-brain']").Click();
        component.WaitForAssertion(() => Assert.Equal(string.Empty, component.FindComponent<DevbookPane>().Instance.RepositoryAlias));

        Chips(component)[1].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForAssertion(() =>
        {
            Assert.Equal("backlog", component.FindComponent<DevbookPane>().Instance.RepositoryAlias);
            Assert.Equal("true", component.Find("[data-testid='devbook-brain-switch-repository']").GetAttribute("aria-checked"));
        });
    }

    // --- The Devbook option names what the pane shows ---------------------------------
    //
    // The header option reads Brain, wears the Brain's accent, and says Brain in its
    // title whenever the pane shows (or would open on) the Brain; Devbook otherwise.

    /// <summary>Nothing pressed is the Brain to the pane, so the option names the
    /// Brain before the pane is open and after.</summary>
    [Fact]
    public void With_nothing_pressed_the_devbook_option_names_the_brain()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        Chips(component);
        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Open the Brain", brain: true));

        DevbookOption(component).Click();

        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Back to Tasks", brain: true));
    }

    [Fact]
    public void With_the_brain_as_the_anchor_the_devbook_option_names_the_brain()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        BrainChip(component).Click();

        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Open the Brain", brain: true));
    }

    [Fact]
    public void With_a_repository_as_the_anchor_the_devbook_option_names_the_devbook()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        Chips(component)[0].Click();

        component.WaitForAssertion(() => AssertDevbookOption(component, "Devbook", "Open the Devbook", brain: false));
    }

    /// <summary>With the Brain and a repository both pressed, the option follows the
    /// pane's <c>Brain | repo</c> switch: the anchor's side first, then whichever
    /// side the reader presses.</summary>
    [Fact]
    public void In_a_mixed_scope_the_devbook_option_follows_the_switch()
    {
        using var harness = CreateHarness(brain: new FakeBrainSettings(null), composeBrain: true);
        var component = Render(harness);

        BrainChip(component).Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });
        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Open the Brain", brain: true));

        DevbookOption(component).Click();
        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Back to Tasks", brain: true));

        component.WaitForElement("[data-testid='devbook-brain-switch-repository']").Click();
        component.WaitForAssertion(() => AssertDevbookOption(component, "Devbook", "Back to Tasks", brain: false));

        component.Find("[data-testid='devbook-brain-switch-brain']").Click();
        component.WaitForAssertion(() => AssertDevbookOption(component, "Brain", "Back to Tasks", brain: true));
    }

    private static IElement DevbookOption(IRenderedComponent<Home> component) =>
        component.WaitForElement("[data-testid='devbook-pane-option']");

    /// <summary>The option's own word, its title, and whether it wears the Brain's
    /// accent. The word is the option's text nodes alone, so a feature status badge
    /// beside it does not count.</summary>
    private static void AssertDevbookOption(IRenderedComponent<Home> component, string word, string title, bool brain)
    {
        var option = component.Find("[data-testid='devbook-pane-option']");

        Assert.Equal(word, string.Concat(option.ChildNodes.OfType<IText>().Select(text => text.Data)).Trim());
        Assert.Equal(title, option.GetAttribute("title"));
        Assert.Equal(brain, option.ClassList.Contains("header-group__option--brain"));
        Assert.Equal("devbook-surface", option.GetAttribute("aria-controls"));
    }

    [Fact]
    public void A_remembered_scope_comes_back_anchor_first_with_the_devbook_option_offered()
    {
        using var harness = CreateHarness(remembered: shell => shell.SetRepositoryScope(["docs", "backlog"]));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);
            Assert.All(Chips(component), chip => Assert.Equal("true", chip.GetAttribute("aria-pressed")));

            // The anchor is marked on its chip, and docs was taken first.
            Assert.Equal("true", Chips(component)[1].GetAttribute("aria-current"));
            Assert.Null(Chips(component)[0].GetAttribute("aria-current"));
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-pane-option']"));
        });

        component.Find("[data-testid='devbook-pane-option']").Click();
        component.WaitForAssertion(() =>
            Assert.Equal("docs", component.FindComponent<DevbookPane>().Instance.RepositoryAlias));
    }

    /// <summary>Requirement "The repository scope is remembered on this device",
    /// .devbook/domain/work/requirements.task.md. The file outlives Settings: a repository
    /// removed since the scope was written is dropped on the way back in, and the rest keep
    /// their order.</summary>
    [Fact]
    public void A_repository_removed()
    {
        // Given a remembered scope of two repositories, one (retired) since removed
        using var harness = CreateHarness(remembered: shell => shell.SetRepositoryScope(["retired", "docs"]));

        // When the app reopens
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        // Then the scope holds the remaining one
        component.WaitForAssertion(() =>
        {
            Assert.Equal(["docs"], state.SelectedRepositoryAliases);
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-pane-option']"));
        });
    }

    /// <summary>Several repositories are a list affordance, so a plural scope restored
    /// onto the Roadmap view goes back to its anchor — the same narrowing a trip to
    /// the Roadmap makes — and the file says so too.</summary>
    [Fact]
    public void A_remembered_plural_scope_restored_onto_the_roadmap_collapses_to_the_anchor()
    {
        using var harness = CreateHarness(remembered: shell =>
        {
            shell.SetLastView("Roadmap");
            shell.SetRepositoryScope(["docs", "backlog"]);
        });
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='roadmap-band']"));
            Assert.Equal(["docs"], state.SelectedRepositoryAliases);
            Assert.Equal(["docs"], harness.Context.Services.GetRequiredService<ShellNavigationStore>().RepositoryScope);
        });
    }

    [Fact]
    public void A_scope_change_is_remembered_and_every_repository_writes_no_key()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var path = ShellNavigationPath(harness.Root);

        Chips(component)[1].Click();
        Chips(component)[0].Click(new MouseEventArgs { CtrlKey = true });

        component.WaitForAssertion(() =>
            Assert.Equal(["docs", "backlog"], new ShellNavigationStore(path).RepositoryScope));

        // Back to every repository: a plain press on docs narrows to it, a second
        // empties the scope.
        Chips(component)[1].Click();
        Chips(component)[1].Click();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(new ShellNavigationStore(path).RepositoryScope);
            Assert.DoesNotContain("repositoryScope", File.ReadAllText(path), StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A launch whose repository registry (<c>config/repos.json</c>) cannot be read
    /// does not know which repositories are configured, so it can tell neither a
    /// removed repository nor the reader's scope. It drops nothing and writes
    /// nothing over the remembered scope; once the registry reads again, the scope
    /// comes back as it was left.
    /// </summary>
    [Fact]
    public void An_unreadable_registry_neither_drops_nor_overwrites_the_remembered_scope()
    {
        using var harness = CreateHarness(
            settings =>
            {
                File.WriteAllText(settings.RegistryPath, "{ this is not json");
                settings.Reload();
                Assert.NotNull(settings.RegistryError);
            },
            remembered: shell => shell.SetRepositoryScope(["docs", "backlog"]));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var path = ShellNavigationPath(harness.Root);

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='view-switch']")));

        // A change the state announces while the registry is unreadable — here the
        // Board's status filter set aside and back — is not a reason to write the
        // failed state's scope.
        component.InvokeAsync(() => state.SetStatusFilterSuspended(true));
        component.InvokeAsync(() => state.SetStatusFilterSuspended(false));

        Assert.Empty(state.SelectedRepositoryAliases);
        Assert.Equal(["docs", "backlog"], new ShellNavigationStore(path).RepositoryScope);

        // The registry reads again: the next pass restores what was remembered.
        var (repositories, errors) = GitHubSettings.ParseText(
            "backlog = JSdotNet/Backlog" + Environment.NewLine + "docs = JSdotNet/Docs");
        Assert.Empty(errors);
        File.Delete(harness.GitHubSettings.RegistryPath);
        harness.GitHubSettings.Reload();
        Assert.IsType<Ok>(harness.GitHubSettings.SetRepositories([.. repositories]).Value);
        Assert.Null(harness.GitHubSettings.RegistryError);

        component.InvokeAsync(() => state.SetStatusFilterSuspended(true));

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["docs", "backlog"], state.SelectedRepositoryAliases);
            Assert.Equal(["docs", "backlog"], new ShellNavigationStore(path).RepositoryScope);
        });
    }

    private static string ShellNavigationPath(string root) => Path.Combine(root, "shell", "shell-navigation.json");

    // --- Archived repositories (local ADR 0029) ----------------------------------------
    //
    // requirements.md#archiving-a-repository: "Pickers and the scope hide an archived
    // repository", "Show archived is remembered on this device" and "A remembered scope
    // drops an archived repository". docs is archived in each of these; backlog stays
    // active.

    private static void DocsArchived(GitHubSettingsStore settings) =>
        Assert.IsType<Ok>(settings.SetRepositoryArchived("docs", archived: true).Value);

    /// <summary>The Show archived switch, inside the footer's gear menu — which is
    /// opened first, the way anybody reaching for it has to.</summary>
    private static IElement ShowArchivedToggle(IRenderedComponent<Home> component)
    {
        OpenDisplayOptions(component);
        return Gear(component).WaitForElement("[data-testid='show-archived-toggle'] [role='switch']");
    }

    /// <summary>Scenario "The repository scope": the Brain chip and backlog, no chip
    /// for the archived repository.</summary>
    [Fact]
    public void An_archived_repository_has_no_scope_chip_while_show_archived_is_off()
    {
        using var harness = CreateHarness(DocsArchived);
        var component = Render(harness);

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["backlog"], Chips(component).Select(chip => chip.TextContent.Trim()));
            Assert.NotNull(BrainChip(component));
        });
        Assert.Equal("false", ShowArchivedToggle(component).GetAttribute("aria-checked"));
    }

    /// <summary>
    /// Show archived sits with Colors in the footer's gear menu, not in the header row: both
    /// are occasional choices. Inside, it is the shared switch named by the
    /// words beside it, outside the scope group where it would read as one more
    /// repository, and flipping it leaves the panel open.
    /// </summary>
    [Fact]
    public void Show_archived_is_a_switch_inside_the_display_options()
    {
        using var harness = CreateHarness(DocsArchived);
        var component = Render(harness);

        Chips(component);
        Assert.Empty(Gear(component).FindAll("[data-testid='show-archived-toggle']"));

        var toggle = ShowArchivedToggle(component);

        Assert.Equal("switch", toggle.GetAttribute("role"));
        Assert.Equal("false", toggle.GetAttribute("aria-checked"));
        Assert.Null(toggle.GetAttribute("aria-label"));
        Assert.Equal("Show archived", Gear(component).Find("#" + toggle.GetAttribute("aria-labelledby")).TextContent.Trim());
        Assert.NotNull(toggle.Closest("[data-testid='app-settings-menu-panel'][role='group']"));
        Assert.Null(toggle.Closest(".app-header__repository-scope"));

        toggle.Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", Gear(component).Find("[data-testid='show-archived-toggle'] [role='switch']").GetAttribute("aria-checked"));
            Assert.NotNull(Gear(component).Find("[data-testid='app-settings-menu-panel']"));
        });
    }

    /// <summary>The gear is a named disclosure: aria-expanded says whether the menu
    /// is out, and Escape or a click outside puts it away again. Settings is its last
    /// entry, a link to the page.</summary>
    [Fact]
    public void The_gear_menu_opens_from_a_named_trigger_and_closes_on_escape_or_outside_click()
    {
        using var harness = CreateHarness(DocsArchived);
        var component = Render(harness);

        var trigger = DisplayOptionsTrigger(component);
        Assert.Equal("Settings", trigger.GetAttribute("aria-label"));
        Assert.Equal("false", trigger.GetAttribute("aria-expanded"));
        Assert.Empty(Gear(component).FindAll("[data-testid='app-settings-menu-panel']"));

        trigger.Click();
        component.WaitForAssertion(() =>
            Assert.Equal("true", DisplayOptionsTrigger(component).GetAttribute("aria-expanded")));
        Assert.Equal(
            DisplayOptionsTrigger(component).GetAttribute("aria-controls"),
            Gear(component).Find("[data-testid='app-settings-menu-panel']").Id);
        var settings = Gear(component).Find("[data-testid='app-settings-menu-panel'] a[data-testid='settings-link']");
        Assert.Equal("settings", settings.GetAttribute("href"));
        Assert.Equal("Settings", settings.TextContent.Trim());

        Gear(component).Find("[data-testid='repository-colours-toggle'] [role='switch']")
            .KeyDown(new KeyboardEventArgs { Key = "Escape" });
        component.WaitForAssertion(() =>
            Assert.Empty(Gear(component).FindAll("[data-testid='app-settings-menu-panel']")));

        DisplayOptionsTrigger(component).Click();
        Gear(component).Find("[data-testid='app-settings-menu-backdrop']").Click();
        component.WaitForAssertion(() =>
        {
            Assert.Empty(Gear(component).FindAll("[data-testid='app-settings-menu-panel']"));
            Assert.Equal("false", DisplayOptionsTrigger(component).GetAttribute("aria-expanded"));
        });
    }

    /// <summary>With nothing archived the switch has nothing to show, so it is
    /// disabled and says why — but still listed, so it can be found.</summary>
    [Fact]
    public void The_show_archived_switch_is_disabled_with_a_note_while_nothing_is_archived()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component);
        var toggle = ShowArchivedToggle(component);

        Assert.True(toggle.HasAttribute("disabled"));
        Assert.Contains("No archived repositories", Gear(component).Find("[data-testid='show-archived-toggle']").TextContent);
    }

    [Fact]
    public void The_show_archived_switch_is_enabled_while_a_repository_is_archived()
    {
        using var harness = CreateHarness(DocsArchived);
        var component = Render(harness);

        var toggle = ShowArchivedToggle(component);

        Assert.False(toggle.HasAttribute("disabled"));
        Assert.DoesNotContain("No archived repositories", Gear(component).Find("[data-testid='show-archived-toggle']").TextContent);
    }

    /// <summary>Scenarios "Show archived is on" and "A restart": the chip comes back
    /// marked Archived in words, and the choice is on disk under its own key for the
    /// next launch on this device.</summary>
    [Fact]
    public void Turning_show_archived_on_offers_the_archived_repository_marked_and_remembers_it()
    {
        using var harness = CreateHarness(DocsArchived);
        var component = Render(harness);
        var path = ShellNavigationPath(harness.Root);

        ShowArchivedToggle(component).Click();

        component.WaitForAssertion(() =>
        {
            var chips = Chips(component);
            Assert.Equal(2, chips.Count);
            Assert.Null(chips[0].GetAttribute("data-archived"));
            Assert.Equal("true", chips[1].GetAttribute("data-archived"));
            Assert.Contains("chip--archived", chips[1].ClassList);
            Assert.Equal("docs (archived)", chips[1].TextContent.Trim());
            Assert.StartsWith("Archived. ", chips[1].GetAttribute("title"), StringComparison.Ordinal);
        });
        Assert.Equal("true", ShowArchivedToggle(component).GetAttribute("aria-checked"));
        Assert.True(new ShellNavigationStore(path).ShowArchivedRepositories);
        Assert.Contains("\"showArchivedRepositories\": true", File.ReadAllText(path), StringComparison.Ordinal);
    }

    /// <summary>Scenario "A restart": a shell opened afresh with the choice on draws
    /// the archived chip and the switch on, read from the file rather than a field.</summary>
    [Fact]
    public void Show_archived_left_on_comes_back_on_with_a_fresh_shell()
    {
        using var harness = CreateHarness(DocsArchived, remembered: shell => shell.SetShowArchivedRepositories(true));
        var component = Render(harness);

        component.WaitForAssertion(() =>
            Assert.Equal(["backlog", "docs (archived)"], Chips(component).Select(chip => chip.TextContent.Trim())));
        Assert.Equal("true", ShowArchivedToggle(component).GetAttribute("aria-checked"));
    }

    /// <summary>Scenario "The repository was archived since": the remembered scope comes
    /// back without the archived repository, backlog alone pressed.</summary>
    [Fact]
    public void A_remembered_scope_drops_a_repository_archived_since_while_show_archived_is_off()
    {
        using var harness = CreateHarness(DocsArchived, remembered: shell => shell.SetRepositoryScope(["backlog", "docs"]));
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["backlog"], state.SelectedRepositoryAliases);
            Assert.Equal("true", Assert.Single(Chips(component)).GetAttribute("aria-pressed"));
        });
    }

    /// <summary>Scenario "Show archived is on" under "A remembered scope drops an
    /// archived repository": both come back pressed.</summary>
    [Fact]
    public void A_remembered_scope_keeps_an_archived_repository_while_show_archived_is_on()
    {
        using var harness = CreateHarness(DocsArchived, remembered: shell =>
        {
            shell.SetShowArchivedRepositories(true);
            shell.SetRepositoryScope(["backlog", "docs"]);
        });
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["backlog", "docs"], state.SelectedRepositoryAliases);
            Assert.All(Chips(component), chip => Assert.Equal("true", chip.GetAttribute("aria-pressed")));
        });
    }

    /// <summary>Turning the switch off takes the archived chip out of the live scope as
    /// well: there is no chip left to say it is pressed.</summary>
    [Fact]
    public void Turning_show_archived_off_takes_an_archived_repository_out_of_the_scope()
    {
        using var harness = CreateHarness(DocsArchived, remembered: shell =>
        {
            shell.SetShowArchivedRepositories(true);
            shell.SetRepositoryScope(["docs"]);
        });
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        component.WaitForAssertion(() => Assert.Equal(["docs"], state.SelectedRepositoryAliases));

        ShowArchivedToggle(component).Click();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(state.SelectedRepositoryAliases);
            Assert.Equal(["backlog"], Chips(component).Select(chip => chip.TextContent.Trim()));
        });
        Assert.False(new ShellNavigationStore(ShellNavigationPath(harness.Root)).ShowArchivedRepositories);
    }

    // --- The repository colour visualization ----------------------------------
    //
    // The switch is here, on the main page, in the footer's gear menu rather than
    // in the Settings page.
    // What it flips is not a shell concern though — it is the settings store's answer to
    // "which hue", which is why turning it off has to empty every surface at once rather
    // than only this one.
    //
    // Asserted on the switch inside the control rather than on the control itself: the
    // shared Toggle puts the test id on the wrapper that holds the track and the label
    // together, because the label is part of the control and a test id on the button
    // alone would name only half of it.

    [Fact]
    public void The_main_page_offers_the_colour_visualization_switch_in_its_gear_menu()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var switchElement = ColourSwitch(component);
        var control = Gear(component).Find("[data-testid='repository-colours-toggle']");
        Assert.NotNull(control.Closest("[data-testid='app-settings-menu-panel']"));

        // A switch and not a disclosure or a selection: nothing opens, nothing is picked
        // out of a set, a fact about the whole workspace changes. So role=switch with
        // aria-checked, and no aria-expanded to suggest otherwise.
        Assert.Equal("switch", switchElement.GetAttribute("role"));
        Assert.Equal("false", switchElement.GetAttribute("aria-checked"));
        Assert.Null(switchElement.GetAttribute("aria-expanded"));

        // Named by the text beside it rather than by an aria-label over the top of it,
        // so the accessible name and the visible one cannot drift apart.
        Assert.Null(switchElement.GetAttribute("aria-label"));
        var labelId = switchElement.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrWhiteSpace(labelId));
        Assert.Equal("Colors", Gear(component).Find("#" + labelId).TextContent.Trim());
        Assert.Contains("Colors", control.TextContent);
    }

    [Fact]
    public void The_switch_is_a_real_button_so_the_keyboard_already_works()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var switchElement = ColourSwitch(component);

        // Enter and Space are the browser's, not ours — which is the whole reason the
        // library draws a switch as a button rather than as a styled div. Asserting the
        // element is the honest version of that test; simulating the two keys would be a
        // test of the renderer rather than of anything this screen decides.
        Assert.Equal("BUTTON", switchElement.TagName);
        Assert.Equal("button", switchElement.GetAttribute("type"));
        Assert.False(switchElement.HasAttribute("disabled"));
    }

    [Fact]
    public void No_chip_carries_a_mark_until_the_visualization_is_turned_on()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        var chips = component.WaitForElements("[data-testid='repository-filter-option']");

        // Off is the first-run answer, and off means the chip's ordinary presentation —
        // the one a repository with nothing configured already had — rather than a
        // "colours off" style invented for the occasion.
        Assert.All(chips, chip => Assert.DoesNotContain("repo-mark", chip.ClassName));
    }

    [Fact]
    public void Turning_the_visualization_on_marks_every_chip()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        ColourSwitch(component).Click();

        component.WaitForAssertion(() =>
        {
            var chips = component.FindAll("[data-testid='repository-filter-option']");
            Assert.Contains("repo-mark--1", chips[0].ClassName);
            Assert.Contains("repo-mark--2", chips[1].ClassName);
            Assert.Equal("true", ColourSwitch(component).GetAttribute("aria-checked"));
        });
    }

    [Fact]
    public void The_toggle_records_the_choice_where_every_surface_reads_it()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        ColourSwitch(component).Click();

        // Not a field on the shell. The point of pressing it here is that the entry list,
        // the sessions pane and the roadmap band read the same answer — and that the
        // answer is on disk before the next launch asks for it.
        component.WaitForAssertion(() => Assert.True(harness.GitHubSettings.Current.ShowRepositoryColours));
        Assert.True(new GitHubSettingsStore(harness.GitHubSettings.SettingsPath).Current.ShowRepositoryColours);
    }

    [Fact]
    public void Turning_the_visualization_off_again_takes_the_marks_back_off()
    {
        using var harness = CreateHarness(ShowingColours);
        var component = Render(harness);

        Assert.Equal("true", ColourSwitch(component).GetAttribute("aria-checked"));

        ColourSwitch(component).Click();

        component.WaitForAssertion(() => Assert.All(
            component.FindAll("[data-testid='repository-filter-option']"),
            chip => Assert.DoesNotContain("repo-mark", chip.ClassName)));

        Assert.Equal("false", ColourSwitch(component).GetAttribute("aria-checked"));

        // Hiding the layer does not unmake the choice underneath it — Settings' swatches
        // still have something to show.
        Assert.Equal(1, harness.GitHubSettings.Current.ColourFor("backlog"));
    }

    // --- Changes made somewhere other than the header ---------------------------------
    //
    // The shell draws itself again for a Tasks change only when the change moved
    // something the header shows. These are changes to exactly that, made through
    // the state rather than through a press on the header — an MCP write, Settings,
    // a restore — so nothing but the state's own Changed reaches the shell.

    [Fact]
    public async Task A_scope_set_outside_the_header_presses_its_chip()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        Assert.All(Chips(component), chip => Assert.Equal("false", chip.GetAttribute("aria-pressed")));

        await component.InvokeAsync(() => state.SetRepositoryFilter("docs"));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("false", Chips(component)[0].GetAttribute("aria-pressed"));
            Assert.Equal("true", Chips(component)[1].GetAttribute("aria-pressed"));
        });
    }

    [Fact]
    public async Task Colours_turned_on_outside_the_header_mark_the_chips_and_check_the_switch()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        Assert.Equal("false", ColourSwitch(component).GetAttribute("aria-checked"));

        await component.InvokeAsync(() => state.SetRepositoryColoursVisible(true));

        component.WaitForAssertion(() =>
        {
            Assert.Contains("repo-mark--1", Chips(component)[0].ClassName);
            Assert.Equal("true", ColourSwitch(component).GetAttribute("aria-checked"));
        });
    }

    /// <summary>And a Tasks change that moves nothing the header shows does not draw
    /// the shell again.</summary>
    [Fact]
    public async Task A_tasks_change_the_header_does_not_show_leaves_the_shell_alone()
    {
        using var harness = CreateHarness();
        var component = Render(harness);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        Chips(component);
        var before = ShellRenderCount.Shell(component);

        await component.InvokeAsync(() => state.SetSelectionMode(true));
        await component.InvokeAsync(() => state.SetSelectionMode(false));

        Assert.Equal(before, ShellRenderCount.Shell(component));
    }

    [Fact]
    public void The_sessions_pane_is_handed_the_gated_answer_too()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        component.WaitForElement("[data-testid='sessions-toggle-button']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='sessions-panel']")));

        // The pane is handed a function rather than a dictionary, so the gate has to be
        // inside the function the shell passes down — the pane itself knows nothing about
        // a visualization and should not have to.
        var colourFor = component.FindComponent<SessionsPane>().Instance.RepositoryColour;
        Assert.NotNull(colourFor);
        Assert.Null(colourFor("JSdotNet/Backlog"));

        ColourSwitch(component).Click();

        component.WaitForAssertion(() => Assert.Equal(
            1,
            component.FindComponent<SessionsPane>().Instance.RepositoryColour!("JSdotNet/Backlog")));
    }

    /// <summary>The switch inside the gear menu's colour control. Found through the
    /// control's test id rather than by its own, because that is where the shared Toggle
    /// puts one — see the section comment above.</summary>
    private static IElement ColourSwitch(IRenderedComponent<Home> component)
    {
        OpenDisplayOptions(component);
        return Gear(component).WaitForElement("[data-testid='repository-colours-toggle'] [role='switch']");
    }

    private static IElement DisplayOptionsTrigger(IRenderedComponent<Home> component) =>
        Gear(component).WaitForElement("button[data-testid='app-settings-menu-button']");

    /// <summary>Opens the footer's gear menu, where Colors and Show archived live,
    /// unless it is already open.</summary>
    private static void OpenDisplayOptions(IRenderedComponent<Home> component)
    {
        var trigger = DisplayOptionsTrigger(component);
        if (trigger.GetAttribute("aria-expanded") == "true") return;

        trigger.Click();
        Gear(component).WaitForElement("[data-testid='app-settings-menu-panel']");
    }

    /// <summary>Turns the identity-hue visualization on, the way somebody using the
    /// gear menu's switch would have before this screen was opened.</summary>
    private static void ShowingColours(GitHubSettingsStore settings) =>
        Assert.IsType<Ok>(settings.SetShowRepositoryColours(true).Value);

    private static IRenderedComponent<Home> Render(Harness harness)
    {
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        // The footer band's end, where Home draws its Settings gear. Rendered beside
        // Home as MainLayout renders the footer beside the page, so the gear's
        // markup is found here and never in Home's own.
        var footerEnd = harness.Context.Render<SectionOutlet>(parameters => parameters.Add(outlet => outlet.SectionName, AppFooter.EndSection));
        var home = harness.Context.Render<Home>();
        FooterEnds.Add(home, footerEnd);
        return home;
    }

    private static readonly ConditionalWeakTable<IRenderedComponent<Home>, IRenderedComponent<SectionOutlet>> FooterEnds = new();

    /// <summary>The footer band's end the rendered Home fills: where the Settings
    /// gear, its panel and its switches are drawn.</summary>
    private static IRenderedComponent<SectionOutlet> Gear(IRenderedComponent<Home> component) =>
        FooterEnds.TryGetValue(component, out var footerEnd)
            ? footerEnd
            : throw new InvalidOperationException("Render Home through Render(harness), which draws the footer end beside it.");

    /// <summary>The gear has left the header for the footer band: Home's own markup
    /// holds no Settings menu, and the band's end holds it, last, opening upward.</summary>
    [Fact]
    public void The_settings_gear_is_drawn_at_the_footer_end_and_not_in_the_header()
    {
        using var harness = CreateHarness();
        var component = Render(harness);

        Chips(component);
        Assert.Empty(component.FindAll("[data-testid='app-settings-menu']"));
        Assert.Empty(component.FindAll(".app-header [data-testid='settings-link']"));

        var trigger = DisplayOptionsTrigger(component);
        Assert.Equal("Settings", trigger.GetAttribute("aria-label"));
        Assert.Contains("header-util", trigger.ClassList);

        OpenDisplayOptions(component);
        var panel = Gear(component).Find("[data-testid='app-settings-menu-panel']");
        Assert.Contains("popover-button__panel--up", panel.ClassList);
        Assert.Contains("popover-button__panel--end", panel.ClassList);
        Assert.Equal("app-settings-menu-panel", panel.Id);
    }

    private static Harness CreateHarness(
        Action<GitHubSettingsStore>? configureRepositories = null,
        Action<ShellNavigationStore>? remembered = null,
        string? repositoriesText = null,
        IBrainSettings? brain = null,
        bool composeBrain = false,
        Backlog.Modules.Work.Abstractions.Tasks.Services.IDevbookReferenceResolver? devbookReferences = null)
    {
        var temp = new TemporaryDirectory("backlog-repository-scope-tests");
        var root = temp.Path;

        // What an earlier run of the shell left in the file, written through a store
        // of its own so the shell under test reads it fresh, as after a relaunch.
        remembered?.Invoke(new ShellNavigationStore(ShellNavigationPath(root)));
        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        // The switchable surfaces under test are on; everything that would put extra
        // chrome or a network call in the way is off.
        _ = featureSettings.SetEnabled(DevPcFeatures.SystemTools, true);
        _ = featureSettings.SetEnabled(SessionFeatures.Sessions, true);
        _ = featureSettings.SetEnabled(AppFeatures.AiAssistant, false);
        _ = featureSettings.SetEnabled(TasksFeatures.GitHubIntegration, false);

        var (repositories, errors) = GitHubSettings.ParseText(
            repositoriesText ?? "backlog = JSdotNet/Backlog" + Environment.NewLine + "docs = JSdotNet/Docs");
        Assert.Empty(errors);

        Assert.IsType<Ok>(gitHubSettings.SetRepositories(
        [
            .. repositories.Select(repository => repository with
            {
                CloneDirectory = RepositoryRoot.Root.FullName,
                DevbookFolders = DevbookFolderSetting.Defaults()
            })
        ]).Value);

        configureRepositories?.Invoke(gitHubSettings);

        var gitHub = new GitHubIntegration(gitHubSettings, new StubGitHubClient(), new StubProbe());
        var devbookFolderSource = new DevbookFolderSource(gitHubSettings, store);

        var context = new BunitContext();
        if (brain is not null) context.Services.AddSingleton(brain);

        // The Brain the Devbook pane reads, over the setting above, the way the
        // application hosts compose it. Off by default, so every test written
        // before the pane read a Brain sees the shell it was written against.
        if (composeBrain)
        {
            var brainSource = new BrainFolderSource(() => brain?.BrainFolder);
            context.Services.AddSingleton<IBrainFolderSource>(brainSource);
            context.Services.AddSingleton<IDevbookPersonalSource>(brainSource);
            context.Services.AddBrainPane();
        }

        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddShellSurfaces();
        context.Services.AddSingleton(new ShellNavigationStore(ShellNavigationPath(root)));
        // Show archived, answered over that file the way the desktop composition does.
        context.Services.AddSingleton<IShowArchivedRepositories>(sp =>
            new ShowArchivedRepositories(sp.GetRequiredService<ShellNavigationStore>()));
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton(new FeedbackReporter(gitHub));
        context.Services.AddSingleton<IAzureFoundryChatClient, StubAzureFoundryChatClient>();
        context.Services.AddSingleton<IDevToolService, UnsupportedDevToolService>();

        // The sessions takeover, with nothing on the machine behind it. A shell test
        // asking whether the takeover replaced the panes should not also be reading
        // whatever the person running it had been doing that morning — and a pane that
        // only worked with rows in it would fail here, which is the point.
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource());
        // And no delivery runs behind it, for the same reason.
        context.Services.AddSingleton<IDeliveryRunSource>(new EmptyRunSource());
        // An empty notification centre, offered only where a test turns its flag on.
        context.Services.AddSingleton<INotificationCentre>(new EmptyNotificationCentre());
        context.Services.TryAddSingleton(TimeProvider.System);
        context.Services.AddSingleton<IAppUpdateService, UnsupportedAppUpdateService>();
        context.Services.AddSingleton<IDevbookFolderSource>(devbookFolderSource);
        // The Roadmap module the way a host wires it: a real plan document under the
        // same storage root, so the band draws what was stored rather than a fixture.
        context.Services.AddSingleton<IRoadmapPlanning>(sp =>
            TasksTestHost.PlanningFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        // The band gathers an item's linked and tagged work through this port before it
        // opens the editor, so a host that composes the band composes the rollup with it.
        context.Services.AddSingleton<IRoadmapItemRollup>(sp =>
            new Backlog.Modules.Work.Adapters.FileSystem.RoadmapItemRollupService(
                TasksTestHost.EntriesFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        context.Services.AddSingleton<IImportedPlanSource>(sp =>
            TasksTestHost.ImportedPlansFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapWorkChanges>(TasksTestHost.WorkChanges());
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        context.Services.AddSingleton<IRoadmapActualHours>(new ScriptedActualHours());
        context.Services.AddSingleton<IRoadmapViewPreferences>(new Backlog.Modules.Work.Adapters.FileSystem.RoadmapViewPreferences(null));
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<DevbookScope>();
        // The pane publishes its open chapter here for the Ask AI source; a pane
        // rendered without it would fail on inject, as the application hosts would.
        context.Services.AddScoped<DevbookOpenChapter>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        // The dashboard takeover, with no provider behind it — see InsightsTestHost.
        _ = context.Services.AddUnavailableInsights("backlog", "backlog-ide");
        context.Services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddScoped(sp => TasksTestHost.StateFor(
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            sp.GetRequiredService<GitHubIntegration>(),
            TasksCopilotCli.Unavailable,
            toasts: sp.GetRequiredService<IToastChannel>(),
            devbookReferences: devbookReferences,
            showArchived: sp.GetRequiredService<IShowArchivedRepositories>()));
        // Home answers the Inbox's Capture button through the module's runner and
        // injects it hard, so a host that renders Home composes the module and
        // picks where its sources are kept, the same as the application hosts do.
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton<ICaptureRunLog>(
            new CaptureRunLogStore(Path.Combine(root, "capture", "capture-runs.json")));
        context.Services.AddSingleton<ICaptureTargetLedger>(
            new CaptureTargetLedgerStore(Path.Combine(root, "capture", "capture-targets.json")));
        context.Services.AddCaptureModule();
        InboxTestHost.AddCaptureDelivery(context.Services);

        TasksTestHost.AddToastChannel(context.Services);
        // The Inbox pane the shell now composes: its state over the in-memory
        // module, the same terms as the Tasks state above.
        _ = InboxTestHost.AddInboxState(context.Services);

        return new Harness(temp, context, gitHubSettings);
    }

    private sealed record Harness(TemporaryDirectory Temp, BunitContext Context, GitHubSettingsStore GitHubSettings) : IDisposable
    {
        public string Root => Temp.Path;

        public void Dispose()
        {
            Context.Dispose();
            TestDatabases.Release(Root);
            Temp.Dispose();
        }
    }

    /// <summary>A repository search that finds one chapter of one repository for
    /// any question, and nothing anywhere else.</summary>
    private sealed class OneChapterSearch(string alias, string path) : IDevbookSearch
    {
        public DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30) =>
            !string.IsNullOrWhiteSpace(query) && string.Equals(repositoryAlias, alias, StringComparison.OrdinalIgnoreCase)
                ? DevbookSearchAnswer.For([new DevbookSearchHit(new DevbookChapterAddress(path, string.Empty, null, null), query, 1)])
                : DevbookSearchAnswer.None;
    }

    /// <summary>A Brain folder setting held in memory, so a test says whether one is
    /// set without a file behind it.</summary>
    private sealed class FakeBrainSettings(string? folder) : IBrainSettings
    {
        public string? BrainFolder { get; private set; } = folder;

        public string? TrySetBrainFolder(string? path)
        {
            BrainFolder = string.IsNullOrWhiteSpace(path) ? null : path;
            Changed?.Invoke();
            return null;
        }

        public event Action? Changed;
    }

    /// <summary>An owner's centre holding nothing, so the notification centre can open.</summary>
    private sealed class EmptyNotificationCentre : INotificationCentre
    {
        public DeviceIdentity ThisDevice { get; } = new(Guid.NewGuid(), "This desktop");

        public event EventHandler<NotificationChanged>? Changed { add { } remove { } }

        public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationView>>([]);

        public Task<JSdotNet.Domain.Results.Result<NotificationAnswer>> AnswerAsync(Guid notificationId, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JSdotNet.Domain.Results.Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class EmptyRunSource : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(DeliveryRunCatalog.Empty);
    }
}
