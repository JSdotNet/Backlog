namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The direction beside the status: a badge-sized picker where the block may state
/// one and the host can write it — a button that names what is in force, opens a
/// menu of every direction, and takes the arrows as shortcuts — the badge where it
/// cannot, and the bare word a record states where nothing places it; and the
/// record asking its pane's scope.
/// </summary>
public sealed class DevbookSyncSelectorTests
{
    private const string Focus = "Blazor._internal.domWrapper.focus";
    private const string AnchorBelow = "backlogAnchorBelow";
    private const string Value = "[data-testid='devbook-sync-value']";

    private static readonly DevbookSyncState Inherited =
        new(DevbookSyncLevel.Unit, null, new DevbookSyncDirection("push", DevbookSyncLevel.Context));

    private static readonly DevbookSyncState InheritedFromPage =
        new(DevbookSyncLevel.Unit, null, new DevbookSyncDirection("report", DevbookSyncLevel.Page));

    private static readonly DevbookSyncState StatedPull =
        new(DevbookSyncLevel.Unit, "pull", new DevbookSyncDirection("pull", DevbookSyncLevel.Unit));

    private static readonly DevbookSyncState StatedSync =
        new(DevbookSyncLevel.Unit, "sync", new DevbookSyncDirection("sync", DevbookSyncLevel.Unit));

    private static readonly DevbookSyncState DefaultReport =
        new(DevbookSyncLevel.Page, null, new DevbookSyncDirection("report", null));

    private static IRenderedComponent<DevbookSyncSelector> Picker(BunitContext context, DevbookSyncState state, List<string?>? picked = null)
    {
        context.JSInterop.SetupVoid(Focus, _ => true).SetVoidResult();
        context.JSInterop.Setup<double[]?>(AnchorBelow, _ => true).SetResult([120.5, 48]);

        return context.Render<DevbookSyncSelector>(parameters => parameters
            .Add(p => p.State, state)
            .Add(p => p.Editable, true)
            .Add(p => p.Label, "Sync direction")
            .Add(p => p.OnChanged, (string? value) => picked?.Add(value)));
    }

    [Fact]
    public void Editable_it_is_one_badge_sized_button_naming_the_direction_in_force()
    {
        using var context = new BunitContext();

        var picker = Picker(context, Inherited);

        var wrapper = picker.Find("[data-testid='devbook-sync']");
        Assert.Contains("sync-select", wrapper.ClassList);
        Assert.True(wrapper.HasAttribute("data-arrow-pad"));
        Assert.False(wrapper.HasAttribute("role"));
        Assert.False(wrapper.HasAttribute("aria-label"));
        Assert.Empty(picker.FindAll("select"));

        var button = Assert.Single(picker.FindAll("button"));
        Assert.Equal("devbook-sync-value", button.GetAttribute("data-testid"));
        Assert.Equal("sync push · from context", button.TextContent);
        Assert.Contains("sync-select__value", button.ClassList);
        Assert.Contains("badge--sync-push", button.ClassList);
        Assert.Equal("menu", button.GetAttribute("aria-haspopup"));
        Assert.Equal("false", button.GetAttribute("aria-expanded"));
        Assert.Equal("Sync direction: sync push · from context", button.GetAttribute("aria-label"));
        Assert.Equal("ArrowUp ArrowLeft ArrowRight ArrowDown", button.GetAttribute("aria-keyshortcuts"));
        Assert.Empty(picker.FindAll("[role='group']"));
        Assert.Empty(picker.FindAll("[tabindex]"));
    }

    [Fact]
    public void The_button_says_whether_the_direction_is_stated_inherited_or_the_default()
    {
        using var context = new BunitContext();

        var stated = Picker(context, StatedPull).Find(Value);
        Assert.Equal("sync pull", stated.TextContent);
        Assert.Contains("badge--sync-pull", stated.ClassList);
        Assert.Equal("Sync direction: sync pull", stated.GetAttribute("aria-label"));
        Assert.Contains("stated here", stated.GetAttribute("title"), StringComparison.Ordinal);

        var fromPage = Picker(context, InheritedFromPage).Find(Value);
        Assert.Equal("sync report · from page", fromPage.TextContent);
        Assert.Contains("badge--sync-report", fromPage.ClassList);
        Assert.Contains("inherited from the page", fromPage.GetAttribute("title"), StringComparison.Ordinal);

        var byDefault = Picker(context, DefaultReport).Find(Value);
        Assert.Equal("sync report · default", byDefault.TextContent);
        Assert.Contains("badge--sync-report", byDefault.ClassList);
        Assert.Contains("the default", byDefault.GetAttribute("title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ArrowRight", "push")]
    [InlineData("ArrowLeft", "pull")]
    [InlineData("ArrowUp", "report")]
    public void An_arrow_on_the_button_states_its_direction_once(string key, string direction)
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, StatedSync, picked);
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Equal([direction], picked);
        Assert.Empty(picker.FindAll("[role='menu']"));
    }

    [Fact]
    public void Down_clears_what_the_block_states_so_it_inherits()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, StatedPull, picked);
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal([(string?)null], picked);
    }

    /// <summary>A key that would state what the block already states is no change,
    /// the way a native <c>change</c> does not fire for the value already
    /// selected — re-raising it would rewrite the same line through the host.</summary>
    [Fact]
    public void A_key_naming_what_the_block_already_states_raises_nothing()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        Picker(context, StatedPull, picked).Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        Picker(context, Inherited, picked).Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Empty(picked);
    }

    /// <summary>The host writes a file per change and reads the block back after,
    /// so until it has, every repeat of a held arrow would pass the "already
    /// stated" check and queue the same write again.</summary>
    [Fact]
    public void A_held_arrow_states_once_and_ignores_its_repeats()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, Inherited, picked);
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowRight", Repeat = true });
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowRight", Repeat = true });

        Assert.Equal(["push"], picked);
    }

    /// <summary>A key held with a modifier belongs to whatever claimed that chord —
    /// Alt+Left is the browser's Back.</summary>
    [Theory]
    [InlineData("ArrowLeft", true, false, false, false)]
    [InlineData("ArrowUp", true, false, false, false)]
    [InlineData("ArrowRight", false, true, false, false)]
    [InlineData("ArrowLeft", false, false, true, false)]
    [InlineData("ArrowUp", false, false, false, true)]
    [InlineData("ArrowDown", false, false, false, true)]
    public void A_key_held_with_a_modifier_is_not_the_pickers(string key, bool alt, bool ctrl, bool meta, bool shift)
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, StatedSync, picked);
        picker.Find(Value).KeyDown(new KeyboardEventArgs
        {
            Key = key,
            AltKey = alt,
            CtrlKey = ctrl,
            MetaKey = meta,
            ShiftKey = shift
        });

        Assert.Empty(picked);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    [InlineData("Tab")]
    [InlineData("Home")]
    [InlineData("p")]
    public void Any_other_key_is_left_alone(string key)
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, Inherited, picked);
        picker.Find(Value).KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Empty(picked);
        Assert.Empty(context.JSInterop.Invocations[Focus]);
    }

    [Fact]
    public void A_click_opens_a_menu_of_every_direction_with_nothing_to_inherit_while_none_is_stated()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, Inherited, picked);
        picker.Find(Value).Click();

        Assert.Equal("true", picker.Find(Value).GetAttribute("aria-expanded"));
        Assert.Single(picker.FindAll("[data-testid='devbook-sync-menu']"));
        var items = picker.FindAll("[role='menuitem']")
            .Select(item => (item.GetAttribute("data-testid"), item.TextContent.Trim(), item.HasAttribute("disabled")))
            .ToList();
        Assert.Equal(
            [
                ("devbook-sync-menu-item-push", "push · chapter → code", false),
                ("devbook-sync-menu-item-pull", "pull · code → chapter", false),
                ("devbook-sync-menu-item-sync", "sync · two-way", false),
                ("devbook-sync-menu-item-report", "report · drift only", false),
                ("devbook-sync-menu-item-off", "off · the sweeps skip it", false)
            ],
            items);
        Assert.Empty(picker.FindAll("[role='separator']"));

        picker.Find("[data-testid='devbook-sync-menu-item-off']").Click();

        Assert.Equal(["off"], picked);
        Assert.Empty(picker.FindAll("[role='menu']"));
    }

    [Fact]
    public void With_a_direction_stated_the_menu_offers_inheriting_again_and_holds_back_the_one_stated()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, StatedSync, picked);
        picker.Find(Value).Click();

        Assert.Equal(
            ["push", "pull", "sync", "report", "off", "inherit"],
            picker.FindAll("[role='menuitem']").Select(item => item.GetAttribute("data-testid")!["devbook-sync-menu-item-".Length..]));
        Assert.Equal(
            ["devbook-sync-menu-item-sync"],
            picker.FindAll("[role='menuitem'][disabled]").Select(item => item.GetAttribute("data-testid")));
        Assert.Single(picker.FindAll("[role='separator']"));

        picker.Find("[data-testid='devbook-sync-menu-item-inherit']").Click();

        Assert.Equal([(string?)null], picked);
    }

    [Theory]
    [InlineData("push", "push")]
    [InlineData("pull", "pull")]
    [InlineData("report", "report")]
    [InlineData("off", "off")]
    [InlineData("inherit", null)]
    public void Picking_from_the_menu_states_that_direction(string item, string? direction)
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var picker = Picker(context, StatedSync, picked);
        picker.Find(Value).Click();
        picker.Find($"[data-testid='devbook-sync-menu-item-{item}']").Click();

        Assert.Equal([direction], picked);
    }

    /// <summary>The menu leaves nothing focused when it closes, so the button that
    /// opened it takes the focus back — after a pick and after Escape alike.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Closing_the_menu_returns_the_focus_to_the_button(bool pick)
    {
        using var context = new BunitContext();

        var picker = Picker(context, StatedSync);
        picker.Find(Value).Click();
        Assert.Single(picker.FindAll("[role='menu']"));
        var focusedWhileOpen = context.JSInterop.Invocations[Focus].Count;

        if (pick)
            picker.Find("[data-testid='devbook-sync-menu-item-push']").Click();
        else
            picker.Find(".context-menu__backdrop").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(picker.FindAll("[role='menu']"));
        // The button is the element the menu was anchored under when it opened.
        var button = Assert.IsType<ElementReference>(Assert.Single(context.JSInterop.Invocations[AnchorBelow]).Arguments[0]).Id;
        picker.WaitForAssertion(() =>
        {
            var focused = context.JSInterop.Invocations[Focus]
                .Select(call => Assert.IsType<ElementReference>(call.Arguments[0]).Id)
                .ToList();
            Assert.False(string.IsNullOrEmpty(button));
            Assert.True(focused.Count > focusedWhileOpen);
            Assert.DoesNotContain(button, focused.Take(focusedWhileOpen));
            Assert.Equal(button, focused[^1]);
        });
    }

    private static string Announced(IRenderedComponent<DevbookSyncSelector> picker) =>
        picker.Find(".sync-select [role='status'][aria-live='polite']").TextContent;

    /// <summary>An arrow changes the value without moving the focus, so the change
    /// is announced in a live region rather than left to the button's new name.</summary>
    [Fact]
    public void An_arrow_announces_the_direction_it_stated()
    {
        using var context = new BunitContext();

        var inheriting = Picker(context, Inherited);
        Assert.Contains("sr-only", inheriting.Find(".sync-select [role='status']").ClassList);
        Assert.Equal(string.Empty, Announced(inheriting));
        inheriting.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal("Sync direction: push", Announced(inheriting));

        var stated = Picker(context, StatedPull);
        stated.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        Assert.Equal("Sync direction: inherit", Announced(stated));
    }

    [Fact]
    public void An_arrow_for_what_is_already_stated_announces_nothing()
    {
        using var context = new BunitContext();
        var picked = new List<string?>();

        var stated = Picker(context, StatedPull, picked);
        stated.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });

        var inheriting = Picker(context, Inherited, picked);
        inheriting.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Empty(picked);
        Assert.Equal(string.Empty, Announced(stated));
        Assert.Equal(string.Empty, Announced(inheriting));
    }

    /// <summary>Enter or Space on the button is a click with no pointer — detail 0,
    /// at (0,0) — so the menu goes under the button rather than to the click's
    /// position.</summary>
    [Fact]
    public void A_menu_opened_from_the_keyboard_sits_under_the_button_not_in_the_corner()
    {
        using var context = new BunitContext();

        var picker = Picker(context, Inherited);
        picker.Find(Value).Click(new MouseEventArgs { Detail = 0, ClientX = 0, ClientY = 0 });

        var style = picker.Find("[data-testid='devbook-sync-menu']").GetAttribute("style");
        Assert.Equal("--context-menu-x: 120.5px; --context-menu-y: 48px", style);
        var anchored = Assert.Single(context.JSInterop.Invocations[AnchorBelow]);
        Assert.IsType<ElementReference>(Assert.Single(anchored.Arguments));
    }

    /// <summary>Where the page cannot say where the button is, the click's own
    /// position stands in rather than the menu staying shut.</summary>
    [Fact]
    public void A_menu_the_page_cannot_place_opens_at_the_pointer()
    {
        using var context = new BunitContext();
        context.JSInterop.SetupVoid(Focus, _ => true);
        context.JSInterop.Setup<double[]?>(AnchorBelow, _ => true).SetResult(null);

        var picker = context.Render<DevbookSyncSelector>(parameters => parameters
            .Add(p => p.State, Inherited)
            .Add(p => p.Editable, true));
        picker.Find(Value).Click(new MouseEventArgs { Detail = 1, ClientX = 30, ClientY = 40 });

        Assert.Equal("--context-menu-x: 30px; --context-menu-y: 40px", picker.Find("[data-testid='devbook-sync-menu']").GetAttribute("style"));
    }

    [Fact]
    public void Read_only_it_is_the_badge_with_the_same_words()
    {
        using var context = new BunitContext();

        var badge = context.Render<DevbookSyncSelector>(parameters => parameters.Add(p => p.State, Inherited));

        Assert.Empty(badge.FindAll("button"));
        Assert.Empty(badge.FindAll(".sync-select"));
        var span = badge.Find("span");
        Assert.Equal("badge badge--sync badge--sync-push", span.GetAttribute("class"));
        Assert.Equal("sync push · context", span.TextContent);
        Assert.Contains("inherited from the context", span.GetAttribute("title"), StringComparison.Ordinal);
    }

    [Fact]
    public void Placed_nowhere_it_shows_only_what_the_block_states_and_nothing_when_it_states_nothing()
    {
        using var context = new BunitContext();

        var fallback = context.Render<DevbookSyncSelector>(parameters => parameters.Add(p => p.Fallback, "off"));
        Assert.Equal("sync off", fallback.Find("span").TextContent);
        Assert.Empty(fallback.FindAll("[data-arrow-pad]"));
        Assert.Empty(fallback.FindAll("button"));

        var nothing = context.Render<DevbookSyncSelector>();
        Assert.Equal(string.Empty, nothing.Markup.Trim());
    }

    [Fact]
    public void A_record_inside_a_scope_asks_it_for_its_own_block_and_writes_through_it()
    {
        using var context = new BunitContext();
        context.JSInterop.SetupVoid(Focus, _ => true);
        var asked = new List<(DevbookMetadataLevel, string?)>();
        var written = new List<(DevbookMetadataLevel, string?, string?)>();
        var scope = new DevbookSyncScope(
            (level, heading) => { asked.Add((level, heading)); return Inherited; },
            (level, heading, direction) => { written.Add((level, heading, direction)); return Task.CompletedTask; });

        var record = context.Render<CascadingValue<DevbookSyncScope>>(parameters => parameters
            .Add(p => p.Value, scope)
            .AddChildContent<MetadataView>(view => view
                .Add(p => p.Metadata, MetadataReader.Parse("type: aggregate"))
                .Add(p => p.Folder, DevbookFolder.Domain)
                .Add(p => p.Level, DevbookMetadataLevel.File)));

        Assert.Contains((DevbookMetadataLevel.File, (string?)null), asked);

        record.Find(Value).KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal([(DevbookMetadataLevel.File, (string?)null, (string?)"push")], written);
    }

    /// <summary>A scope that does not describe a block — the pane's scope for a
    /// chapter record — gives the record no picker, only the word it states.</summary>
    [Fact]
    public void A_record_the_scope_does_not_describe_gets_no_picker()
    {
        using var context = new BunitContext();
        var scope = new DevbookSyncScope((_, _) => null, (_, _, _) => Task.CompletedTask);

        var stating = context.Render<CascadingValue<DevbookSyncScope>>(parameters => parameters
            .Add(p => p.Value, scope)
            .AddChildContent<MetadataView>(view => view
                .Add(p => p.Metadata, MetadataReader.Parse("type: aggregate\nsync: pull"))
                .Add(p => p.Folder, DevbookFolder.Domain)
                .Add(p => p.HeadingText, "Order")));

        Assert.Empty(stating.FindAll(".sync-select"));
        Assert.Equal("sync pull", stating.Find("[data-testid='devbook-sync']").TextContent);

        var silent = context.Render<CascadingValue<DevbookSyncScope>>(parameters => parameters
            .Add(p => p.Value, scope)
            .AddChildContent<MetadataView>(view => view
                .Add(p => p.Metadata, MetadataReader.Parse("type: aggregate"))
                .Add(p => p.Folder, DevbookFolder.Domain)
                .Add(p => p.HeadingText, "Order")));

        Assert.Empty(silent.FindAll("[data-testid='devbook-sync']"));
    }

    /// <summary>A block the scope describes but will not let the reader change — a
    /// chapter with a direction of its own — draws the badge, not the picker.</summary>
    [Fact]
    public void A_record_the_scope_describes_but_refuses_to_change_draws_the_badge()
    {
        using var context = new BunitContext();
        var scope = new DevbookSyncScope(
            (_, _) => StatedPull,
            (_, _, _) => Task.CompletedTask,
            (level, _) => level == DevbookMetadataLevel.File);

        var record = context.Render<CascadingValue<DevbookSyncScope>>(parameters => parameters
            .Add(p => p.Value, scope)
            .AddChildContent<MetadataView>(view => view
                .Add(p => p.Metadata, MetadataReader.Parse("type: aggregate"))
                .Add(p => p.Folder, DevbookFolder.Domain)
                .Add(p => p.HeadingText, "Order")));

        Assert.Empty(record.FindAll(".sync-select"));
        Assert.Empty(record.FindAll("button.badge--sync"));
        var badge = record.Find("[data-testid='devbook-sync']");
        Assert.Contains("badge--sync-pull", badge.ClassList);
        Assert.Equal("sync pull", badge.TextContent);
    }

    [Fact]
    public void Outside_a_devbook_folder_a_scope_is_not_asked()
    {
        using var context = new BunitContext();
        var scope = new DevbookSyncScope((_, _) => Inherited);

        var record = context.Render<CascadingValue<DevbookSyncScope>>(parameters => parameters
            .Add(p => p.Value, scope)
            .AddChildContent<MetadataView>(view => view.Add(p => p.Metadata, MetadataReader.Parse("status: draft"))));

        Assert.Empty(record.FindAll("[data-testid='devbook-sync']"));
    }

    /// <summary>bUnit cannot see a default refused, so the refusal is read where it
    /// lives: the picker's arrows, unmodified, on the picker's own button, and only
    /// the default.</summary>
    [Fact]
    public void Components_js_refuses_the_pickers_arrows_their_scroll_and_nothing_else()
    {
        var listener = ComponentsScript.Region("const ARROW_PAD_SWALLOWED_KEYS", "});");

        Assert.Contains("'ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight'", listener, StringComparison.Ordinal);
        Assert.Contains("event.altKey || event.ctrlKey || event.metaKey || event.shiftKey", listener, StringComparison.Ordinal);
        Assert.Contains("[data-arrow-pad] > button", listener, StringComparison.Ordinal);
        Assert.Contains("event.preventDefault()", listener, StringComparison.Ordinal);
        Assert.DoesNotContain("stopPropagation", listener, StringComparison.Ordinal);
    }
}
