namespace Backlog.ArchitectureTests;

/// <summary>Two steps that run at the same time share one box, and each stays a whole step card on its own slot.</summary>
/// <remarks>Slots and step cards: .devbook/design/interaction-guidelines.md#map-layout</remarks>
public class FactoryPairedCardTests
{
    /// <summary>A shared row divides its width with a zero <c>flex</c> basis. In a column that basis is a
    /// height, so the card collapses under its own text.</summary>
    [Fact]
    public void In_the_vertical_map_a_paired_card_keeps_its_own_height()
    {
        var css = File.ReadAllText(Path.Combine(
            Repository.Root.FullName, "src", "Modules", "Factory", "Backlog.Modules.Factory.UI", "wwwroot", "factory.css"));

        var card = CssRules.Effective(
            css, ".factory-map--vertical .factory-lane__steps .factory-pair__cards > .factory-card");

        Assert.Equal("0 0 auto", card.GetValueOrDefault("flex"));
    }
}
