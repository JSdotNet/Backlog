using Bunit;

using static Backlog.Desktop.UI.UnitTests.TechnologyViewTests;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Technology inspector's opening sections
/// (<c>.devbook/domain/devbook/requirements.md#requirement-the-inspector-opens-on-status-sits-on-and-used-by</c>):
/// whatever a technology's type, status, sits on and used by come first, and the
/// section its type chooses follows them. Over the whole panel and a real folder,
/// as <see cref="TechnologyViewTests"/> renders it; a class of its own because the
/// case "A package" names the start of the lens cases' "A package with a version".
/// </summary>
public sealed class TechnologyInspectorTests : IDisposable
{
    private readonly List<TemporaryDirectory> _roots = [];

    [Fact]
    public async Task A_package()
    {
        // Given: a technology of type package.
        await using var harness = CreateHarness(_roots, false, Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Polly", "package", version: "8.4.0", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When: the reader selects it, and the inspector opens on it.
        Row(component, "Polly").Click();

        // Then
        var inspector = component.Find("[data-testid='technology-overview-panel'] [data-testid='technology-inspector']");
        Assert.Equal("Polly", OverviewInspectorTitle(component));
        Assert.Equal(["status", "sits-on", "used-by", "lens"], SectionOrder(inspector));
        Assert.Equal("package", inspector.QuerySelector("[data-testid='technology-lens']")!.GetAttribute("data-lens"));
        Assert.NotNull(inspector.QuerySelector("[data-testid='technology-inspector-state-select']"));
    }

    [Fact]
    public async Task A_type_with_no_section_of_its_own()
    {
        // Given: a technology of type protocol.
        await using var harness = CreateHarness(_roots, false, Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Model Context Protocol", "protocol", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When: the reader selects it, and the inspector opens on it.
        Row(component, "Model Context Protocol").Click();

        // Then
        var inspector = component.Find("[data-testid='technology-overview-panel'] [data-testid='technology-inspector']");
        Assert.Equal("Model Context Protocol", OverviewInspectorTitle(component));
        Assert.Equal(["status", "sits-on", "used-by"], SectionOrder(inspector));
        Assert.NotNull(inspector.QuerySelector("[data-testid='technology-inspector-state-select']"));
    }

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            root.Dispose();
        }
    }
}
