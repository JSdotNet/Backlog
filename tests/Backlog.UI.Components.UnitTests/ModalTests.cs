namespace Backlog.UI.Components.UnitTests;

public sealed class ModalTests
{
    [Fact]
    public void A_closed_dialog_puts_nothing_in_the_document()
    {
        // Nothing behind it should be reachable through a hidden node, so the
        // closed state is an absence rather than a `hidden` attribute.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters.AddChildContent("<p>Body</p>"));

        Assert.Equal(string.Empty, modal.Markup.Trim());
    }

    [Fact]
    public void An_open_dialog_is_a_modal_dialog_labelled_by_its_title()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Title, "Delete entry")
            .AddChildContent("<p>Body</p>"));

        var dialog = modal.Find("dialog.modal-layer");

        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal(modal.Find(".modal__title").Id, dialog.GetAttribute("aria-labelledby"));
        Assert.False(dialog.HasAttribute("aria-label"));
    }

    [Fact]
    public void An_open_dialog_is_one_dialog_with_no_second_dialog_nested_in_it()
    {
        // The native layer is a dialog to assistive technology already; a role=dialog
        // panel inside it was announced as a second dialog within the first.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Title, "Skip Techorama")
            .AddChildContent("<p>Body</p>"));

        Assert.Single(modal.FindAll("dialog"));
        Assert.Empty(modal.FindAll("[role='dialog']"));
        Assert.Empty(modal.FindAll("[aria-modal]:not(dialog)"));
    }

    [Fact]
    public void A_dialog_a_host_names_by_its_own_reference_carries_that_name_and_description_on_the_layer()
    {
        // The update window and the sync activity pass no Title: they splat
        // aria-labelledby and aria-describedby. Those name the one dialog, the layer,
        // and a named panel inside it would read as a region landmark.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Element, "section")
            .AddUnmatched("aria-labelledby", "update-title")
            .AddUnmatched("aria-describedby", "update-body")
            .AddUnmatched("data-kind", "update")
            .AddChildContent("<h2 id=\"update-title\">Update ready</h2><p id=\"update-body\">Restart to finish.</p>"));

        var layer = modal.Find("dialog.modal-layer");
        Assert.Equal("update-title", layer.GetAttribute("aria-labelledby"));
        Assert.Equal("update-body", layer.GetAttribute("aria-describedby"));
        Assert.False(layer.HasAttribute("aria-label"));

        var panel = modal.Find("section");
        Assert.False(panel.HasAttribute("aria-labelledby"));
        Assert.False(panel.HasAttribute("aria-describedby"));
        Assert.Equal("update", panel.GetAttribute("data-kind"));
    }

    [Fact]
    public void An_open_dialog_is_rooted_in_a_native_dialog_element()
    {
        // A pane that sets container-type (the Inbox does) becomes the containing
        // block of every position: fixed descendant, so an inline backdrop was
        // clipped to the pane and painted under its neighbour. A <dialog> opened
        // with showModal() lives in the browser's top layer, which no ancestor's
        // containment, transform or stacking context can reach.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        var root = Assert.Single(modal.Nodes.OfType<AngleSharp.Dom.IElement>());

        Assert.Equal("dialog", root.NodeName.ToLowerInvariant());
        Assert.Contains("modal-layer", root.ClassList);

        var backdrop = Assert.Single(root.Children);
        Assert.Contains("modal-backdrop", backdrop.ClassList);
        Assert.NotNull(backdrop.QuerySelector(".modal"));
    }

    [Fact]
    public void The_layer_is_open_in_markup_so_a_missing_script_still_shows_the_dialog()
    {
        // A closed <dialog> is display: none. If the script never runs, showModal()
        // never happens — and a dialog the reader cannot see is worse than one drawn
        // in place, so the layer is rendered open and the script upgrades it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        Assert.True(modal.Find("dialog.modal-layer").HasAttribute("open"));
    }

    [Fact]
    public void The_layer_carries_the_dialogs_name_and_the_panel_inside_it_carries_no_role()
    {
        // The native <dialog> is the one dialog assistive technology meets, so it
        // carries the name rather than being announced as a bare "dialog".
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var titled = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Title, "Delete entry")
            .AddChildContent("<p>Body</p>"));
        var labelled = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.AriaLabel, "Entry actions")
            .AddChildContent("<p>Body</p>"));

        var titledLayer = titled.Find("dialog.modal-layer");
        Assert.Equal(titled.Find(".modal__title").Id, titledLayer.GetAttribute("aria-labelledby"));
        Assert.False(titledLayer.HasAttribute("aria-label"));
        Assert.False(titled.Find(".modal").HasAttribute("role"));

        var labelledLayer = labelled.Find("dialog.modal-layer");
        Assert.Equal("Entry actions", labelledLayer.GetAttribute("aria-label"));
        Assert.False(labelledLayer.HasAttribute("aria-labelledby"));
    }

    /// <summary>The script has settled the focus, on the dialog's own content or on
    /// the dialog. A second focus from here would take it off the content again.</summary>
    [Fact]
    public void A_dialog_the_script_focused_is_not_focused_again()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogShowModalLayer", _ => true).SetResult(true);

        context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        Assert.Empty(context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
        Assert.Single(context.JSInterop.Invocations["backlogContainFocus"]);
    }

    [Fact]
    public void Opening_shows_the_layer_modally_and_closing_closes_it()
    {
        // showModal() is what puts the layer in the top layer; a <dialog> merely
        // rendered with `open` would sit in the pane like the backdrop did. The
        // layer is shown before the focus moves in, and only after the focus that
        // opened it is recorded: showModal() itself moves the focus.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        var layerId = modal.Find("dialog.modal-layer").Id;
        var show = Assert.Single(context.JSInterop.Invocations["backlogShowModalLayer"]);
        Assert.Equal(layerId, show.Arguments[0]);
        Assert.Equal(modal.Find(".modal").Id, show.Arguments[1]);

        var order = context.JSInterop.Invocations
            .Select(invocation => invocation.Identifier)
            .ToList();
        Assert.True(
            order.IndexOf("backlogCaptureFocus") < order.IndexOf("backlogShowModalLayer"),
            "The opener is recorded before showModal() moves the focus.");
        Assert.True(
            order.IndexOf("backlogShowModalLayer") < order.IndexOf("Blazor._internal.domWrapper.focus"),
            "The layer is shown before the dialog takes the focus.");

        Assert.Empty(context.JSInterop.Invocations["backlogCloseModalLayer"]);

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        var close = Assert.Single(context.JSInterop.Invocations["backlogCloseModalLayer"]);
        Assert.Equal(layerId, close.Arguments[0]);
    }

    [Fact]
    public async Task A_dialog_torn_out_while_open_closes_its_layer()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        await context.DisposeComponentsAsync();

        Assert.Single(context.JSInterop.Invocations["backlogCloseModalLayer"]);
    }

    [Fact]
    public void A_dialog_that_never_opened_shows_no_layer()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters.AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        Assert.Empty(context.JSInterop.Invocations["backlogShowModalLayer"]);
        Assert.Empty(context.JSInterop.Invocations["backlogCloseModalLayer"]);
    }

    [Fact]
    public void Without_a_title_the_dialog_carries_its_own_label()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.AriaLabel, "Entry actions")
            .AddChildContent("<p>Body</p>"));

        Assert.Equal("Entry actions", modal.Find("dialog.modal-layer").GetAttribute("aria-label"));
    }

    [Fact]
    public void A_host_re_rendering_while_open_does_not_re_focus_the_dialog()
    {
        // Typing into a field inside the dialog re-renders the host, which
        // re-passes Open="true" unchanged into this component. That must not
        // look like the dialog opening again, or every keystroke would drag
        // focus back onto the dialog container and out of the field.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        Assert.Single(context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);

        modal.Render(parameters => parameters.Add(m => m.Open, true));
        modal.Render(parameters => parameters.Add(m => m.Open, true));

        Assert.Single(context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
    }

    [Fact]
    public void Escape_closes_the_dialog_only_when_it_is_allowed_to()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var closed = 0;
        var ignored = 0;

        var closes = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.OnClosed, () => closed++)
            .AddChildContent("<p>Body</p>"));
        var stays = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.CloseOnEscape, false)
            .Add(m => m.OnClosed, () => ignored++)
            .AddChildContent("<p>Body</p>"));

        closes.Find(".modal").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        stays.Find(".modal").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, closed);
        Assert.Equal(0, ignored);
        Assert.Equal(string.Empty, closes.Markup.Trim());
    }

    [Fact]
    public void A_key_pressed_in_the_dialog_does_not_reach_the_host_behind_it()
    {
        // The shell closes a whole surface on Escape through an @onkeydown on the
        // surface's <main>, and a dialog opened from that surface is a DOM child of
        // it. Without a boundary the one Escape closed the dialog and then the
        // System tools pane under it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var closed = 0;
        var hostHeard = 0;

        var host = context.Render(builder =>
        {
            builder.OpenElement(0, "main");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, () => hostHeard++));
            builder.OpenComponent<Modal>(2);
            builder.AddComponentParameter(3, nameof(Modal.Open), true);
            builder.AddComponentParameter(4, nameof(Modal.OnClosed), EventCallback.Factory.Create(this, () => closed++));
            builder.AddComponentParameter(5, nameof(Modal.ChildContent), (RenderFragment)(b => b.AddMarkupContent(0, "<p>Body</p>")));
            builder.CloseComponent();
            builder.CloseElement();
        });

        host.Find(".modal").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, closed);
        Assert.Equal(0, hostHeard);
    }

    [Fact]
    public void A_backdrop_click_closes_the_dialog_only_when_it_is_allowed_to()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var closed = 0;
        var ignored = 0;

        var closes = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.OnClosed, () => closed++)
            .AddChildContent("<p>Body</p>"));
        var stays = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.CloseOnBackdropClick, false)
            .Add(m => m.OnClosed, () => ignored++)
            .AddChildContent("<p>Body</p>"));

        closes.Find(".modal-backdrop").Click();
        stays.Find(".modal-backdrop").Click();

        Assert.Equal(1, closed);
        Assert.Equal(0, ignored);
    }

    [Fact]
    public void The_host_can_choose_the_element_the_classes_and_whether_the_body_is_wrapped()
    {
        // Slice 5 leaned on exactly these hooks to keep the app's dialog DOM
        // unchanged while the behaviour moved into the library.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Element, "section")
            .Add(m => m.BaseClass, "entry-dialog")
            .Add(m => m.BackdropCssClass, "entry-dialog__scrim")
            .Add(m => m.UseBodyWrapper, false)
            .Add(m => m.Header, "<header class=\"entry-dialog__head\">Head</header>")
            .AddChildContent("<p class=\"entry-dialog__body\">Body</p>"));

        var dialog = modal.Find("section.entry-dialog");

        Assert.Equal("section", dialog.NodeName.ToLowerInvariant());
        Assert.Equal("entry-dialog", dialog.GetAttribute("class"));
        Assert.NotNull(modal.Find(".entry-dialog__scrim"));
        Assert.Empty(modal.FindAll(".modal__body"));
        Assert.Empty(modal.FindAll(".modal__header"));
        Assert.NotNull(modal.Find(".entry-dialog__head"));
        Assert.Equal("p", dialog.Children.Last().NodeName.ToLowerInvariant());
    }

    [Fact]
    public void The_footer_is_only_rendered_when_there_is_one()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var without = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));
        var with = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.Footer, "<button type=\"button\">Ok</button>")
            .AddChildContent("<p>Body</p>"));

        Assert.Empty(without.FindAll(".modal__footer"));
        Assert.NotNull(with.Find(".modal__footer button"));
    }
    [Fact]
    public void Closing_gives_the_focus_back_to_the_control_that_opened_the_dialog()
    {
        // The rule every dialog in the app inherits from here: a reader who opened
        // this from a control has to land back on it, not on the document body at
        // the top of the page.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        Assert.Single(context.JSInterop.Invocations["backlogCaptureFocus"]);
        Assert.Empty(context.JSInterop.Invocations["backlogRestoreFocus"]);

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void Escape_gives_the_focus_back_without_the_host_doing_anything()
    {
        // Escape sets Open from inside the component, so no parameter changes and
        // a host that never binds Open sees no transition. The restore is driven
        // off the render instead, and has to happen anyway.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        modal.Find(".modal").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void A_host_can_name_the_control_the_focus_goes_back_to()
    {
        // A captured element does not survive its own re-render, and the footer
        // that opens a dialog is exactly the sort of thing that re-renders while
        // the dialog is up. A name does survive it.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.RestoreFocusToId, "app-version-button")
            .AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters
            .Add(m => m.Open, false)
            .Add(m => m.RestoreFocusToId, "app-version-button"));

        var invocation = Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);

        Assert.Equal("app-version-button", invocation.Arguments[1]);
    }

    [Fact]
    public void A_dialog_that_never_opened_gives_nothing_back()
    {
        // Saying it anyway would move a focus the reader put somewhere else.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters.AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        Assert.Empty(context.JSInterop.Invocations["backlogCaptureFocus"]);
        Assert.Empty(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public async Task A_dialog_torn_out_while_open_still_gives_the_focus_back()
    {
        // A host that stops rendering the dialog has closed it, and no further
        // render of this component will run to notice.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        await context.DisposeComponentsAsync();

        Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void A_host_re_rendering_while_open_does_not_give_the_focus_back_early()
    {
        // The mirror of the re-focus guard: an unchanged Open="true" must not look
        // like a close either, or typing in a field would throw the reader out of
        // the dialog.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters.Add(m => m.Open, true));
        modal.Render(parameters => parameters.Add(m => m.Open, true));

        Assert.Single(context.JSInterop.Invocations["backlogCaptureFocus"]);
        Assert.Empty(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void A_backdrop_click_that_leaves_the_dialog_open_puts_the_focus_back_inside_it()
    {
        // The browser drops the focus on the body when the backdrop is clicked,
        // and Escape is listened for on the dialog itself — so a dialog that
        // refuses the backdrop click would be left open with no keyboard way out
        // unless the focus is taken back.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var closed = 0;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .Add(m => m.CloseOnBackdropClick, false)
            .Add(m => m.OnClosed, () => closed++)
            .AddChildContent("<p>Body</p>"));

        Assert.Single(context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);

        modal.Find(".modal-backdrop").Click();

        Assert.Equal(0, closed);
        Assert.Equal(2, context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count);
    }

    [Fact]
    public void A_backdrop_click_that_closes_the_dialog_does_not_chase_the_focus()
    {
        // Nothing to put the focus back into: the dialog is going, and the
        // restore path is what has the say about where the focus lands.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        modal.Find(".modal-backdrop").Click();

        Assert.Single(context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
        Assert.Equal(string.Empty, modal.Markup.Trim());
    }

    [Fact]
    public void An_open_dialog_keeps_the_tab_key_inside_itself()
    {
        // Tab must cycle within the dialog rather than walk out into the page
        // behind it — the same containment the sheet has, armed on the dialog
        // element by its own id.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        var invocation = Assert.Single(context.JSInterop.Invocations["backlogContainFocus"]);

        Assert.Equal(modal.Find(".modal").Id, invocation.Arguments[0]);
    }

    [Fact]
    public void Closing_lets_the_containment_go_and_still_gives_the_focus_back()
    {
        // Containment dies with the element it was armed on; the focus goes back
        // afterwards, out of the record components.js keeps by id. A dialog that
        // released nothing would leave a keydown listener behind.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        Assert.Single(context.JSInterop.Invocations["backlogReleaseFocusContainment"]);
        Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void A_dialog_that_never_opened_contains_nothing()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters.AddChildContent("<p>Body</p>"));

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        Assert.Empty(context.JSInterop.Invocations["backlogContainFocus"]);
        Assert.Empty(context.JSInterop.Invocations["backlogReleaseFocusContainment"]);
    }

    [Fact]
    public async Task A_dialog_torn_out_while_open_lets_the_containment_go_too()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddChildContent("<p>Body</p>"));

        await context.DisposeComponentsAsync();

        Assert.Single(context.JSInterop.Invocations["backlogReleaseFocusContainment"]);
        Assert.Single(context.JSInterop.Invocations["backlogRestoreFocus"]);
    }

    [Fact]
    public void A_host_can_still_name_the_dialog_element_itself()
    {
        // The id is written before the splat, so a host that has its own name for
        // the dialog keeps it — and the containment has to be armed on that name,
        // not on the generated one. Addressing the generated id would look up an
        // element that does not exist, contain nothing, and report nothing: a
        // host-named dialog would silently keep the very defect this fixes.
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var modal = context.Render<Modal>(parameters => parameters
            .Add(m => m.Open, true)
            .AddUnmatched("id", "host-named-dialog")
            .AddChildContent("<p>Body</p>"));

        Assert.Equal("host-named-dialog", modal.Find(".modal").Id);

        var contain = Assert.Single(context.JSInterop.Invocations["backlogContainFocus"]);
        Assert.Equal("host-named-dialog", contain.Arguments[0]);

        modal.Render(parameters => parameters.Add(m => m.Open, false));

        var release = Assert.Single(context.JSInterop.Invocations["backlogReleaseFocusContainment"]);
        Assert.Equal("host-named-dialog", release.Arguments[0]);
    }
}
