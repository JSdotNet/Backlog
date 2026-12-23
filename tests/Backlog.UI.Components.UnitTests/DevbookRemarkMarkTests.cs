namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The mark beside a page that has remarks: a filled count while any is open, a quiet
/// ring once all are resolved, nothing without remarks. The drawing is hidden from a
/// screen reader and the state is read in words after the row's label.
/// </summary>
public sealed class DevbookRemarkMarkTests
{
    [Fact]
    public void Open_remarks_are_a_count_read_as_open_remarks()
    {
        using var context = new BunitContext();

        var mark = context.Render<DevbookRemarkMark>(parameters => parameters
            .Add(component => component.Open, 2)
            .Add(component => component.Resolved, 1));

        var root = mark.Find("[data-testid='devbook-remark-mark']");
        Assert.Equal("open", root.GetAttribute("data-state"));
        Assert.Equal("2", root.QuerySelector("[aria-hidden='true']")!.TextContent.Trim());
        Assert.Equal(", 2 open remarks", root.QuerySelector(".sr-only")!.TextContent);
    }

    [Fact]
    public void One_open_remark_is_read_in_the_singular()
    {
        using var context = new BunitContext();

        var mark = context.Render<DevbookRemarkMark>(parameters => parameters.Add(component => component.Open, 1));

        Assert.Equal(", 1 open remark", mark.Find(".sr-only").TextContent);
    }

    [Fact]
    public void Resolved_remarks_alone_are_a_ring_with_no_count()
    {
        using var context = new BunitContext();

        var mark = context.Render<DevbookRemarkMark>(parameters => parameters.Add(component => component.Resolved, 3));

        var root = mark.Find("[data-testid='devbook-remark-mark']");
        Assert.Equal("resolved", root.GetAttribute("data-state"));
        Assert.Equal(string.Empty, root.QuerySelector("[aria-hidden='true']")!.TextContent.Trim());
        Assert.Equal(", remarks resolved", root.QuerySelector(".sr-only")!.TextContent);
    }

    [Fact]
    public void An_open_count_that_can_be_pressed_is_a_button_named_by_where_it_goes()
    {
        using var context = new BunitContext();
        var pressed = 0;

        var mark = context.Render<DevbookRemarkMark>(parameters => parameters
            .Add(component => component.Open, 2)
            .Add(component => component.Subject, "Glossary")
            .Add(component => component.OnOpen, () => pressed++));

        var button = mark.Find("button[data-testid='devbook-remark-mark']");
        Assert.Equal("2 open remarks, go to the first in Glossary", button.GetAttribute("aria-label"));
        button.Click();
        Assert.Equal(1, pressed);
    }

    [Fact]
    public void A_resolved_ring_is_never_a_button()
    {
        using var context = new BunitContext();

        var mark = context.Render<DevbookRemarkMark>(parameters => parameters
            .Add(component => component.Resolved, 1)
            .Add(component => component.OnOpen, () => { }));

        Assert.Empty(mark.FindAll("button"));
    }

    [Fact]
    public void No_remarks_draw_nothing()
    {
        using var context = new BunitContext();

        var mark = context.Render<DevbookRemarkMark>();

        Assert.Empty(mark.Markup.Trim());
    }
}
