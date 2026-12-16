namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// What a screen reader calls a diagram: a drawn diagram has no caption, so its
/// accessible name is the only place its title reaches a reader. A diagram its host
/// titled is named by that title; one it did not is named by its language.
/// </summary>
public sealed class DiagramViewNameTests
{
    [Theory]
    [InlineData("mermaid")]
    [InlineData("plantuml")]
    public void A_titled_diagram_is_named_by_its_title(string language)
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var diagram = context.Render<DiagramView>(parameters => parameters
            .Add(d => d.Source, "graph TD; a-->b;")
            .Add(d => d.Language, language)
            .Add(d => d.Title, "Capture flow"));

        Assert.Equal("Capture flow", diagram.Find("[data-testid='diagram-view']").GetAttribute("aria-label"));
        Assert.Equal("Capture flow", diagram.Find(".diagram-view__canvas").GetAttribute("aria-label"));
    }

    [Fact]
    public void A_titled_diagram_in_running_text_is_named_by_its_title()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var diagram = context.Render<DiagramView>(parameters => parameters
            .Add(d => d.Source, "graph TD; a-->b;")
            .Add(d => d.Language, "mermaid")
            .Add(d => d.Title, "Auto-save")
            .Add(d => d.Inline, true));

        Assert.Equal("Auto-save", diagram.Find(".diagram-view__canvas").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("mermaid", "mermaid diagram source visualization")]
    [InlineData(null, "Diagram source visualization")]
    public void An_untitled_diagram_is_named_by_its_language(string? language, string name)
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var diagram = context.Render<DiagramView>(parameters => parameters
            .Add(d => d.Source, "graph TD; a-->b;")
            .Add(d => d.Language, language));

        Assert.Equal(name, diagram.Find("[data-testid='diagram-view']").GetAttribute("aria-label"));
        Assert.Equal(name, diagram.Find(".diagram-view__canvas").GetAttribute("aria-label"));
    }

    [Fact]
    public void An_untitled_diagram_nothing_can_draw_is_captioned_Diagram()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var diagram = context.Render<DiagramView>(parameters => parameters
            .Add(d => d.Source, "@startuml\nA -> B\n@enduml")
            .Add(d => d.Language, "plantuml"));

        Assert.Equal("Diagram", diagram.Find(".diagram-view__title").TextContent);
        Assert.Equal("plantuml diagram source visualization", diagram.Find(".diagram-view__canvas").GetAttribute("aria-label"));
    }
}
