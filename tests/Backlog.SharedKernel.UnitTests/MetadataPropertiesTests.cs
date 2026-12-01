using Backlog.SharedKernel.Metadata;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// A <c>meta</c> block read as the list of properties a Brain note's Properties panel
/// draws (.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane): every
/// field the author wrote, in the order they wrote it, known to the schema or not.
/// </summary>
public sealed class MetadataPropertiesTests
{
    [Fact]
    public void Every_field_comes_back_in_the_order_the_block_writes_it()
    {
        var properties = MetadataReader.ReadProperties("""
            type: meeting-note
            date: 2026-10-01
            customer: Amsterdam
            attendees: [Ann, Bob]
            tasks:
              - 3f1c
              - 9a2e
            """);

        Assert.Equal(["type", "date", "customer", "attendees", "tasks"], properties.Select(p => p.Key));
        Assert.Equal(["meeting-note"], properties[0].Values);
        Assert.Equal(["Ann", "Bob"], properties[3].Values);
        Assert.Equal(["3f1c", "9a2e"], properties[4].Values);
    }

    [Fact]
    public void A_field_with_no_value_is_left_out()
    {
        var properties = MetadataReader.ReadProperties("""
            type: person
            related: []
            issue: null
            repos:
            life: work
            """);

        Assert.Equal(["type", "life"], properties.Select(p => p.Key));
    }

    [Fact]
    public void A_key_written_twice_keeps_its_first_place_and_its_last_value()
    {
        var properties = MetadataReader.ReadProperties("""
            life: work
            type: person
            life: personal
            """);

        Assert.Equal(["life", "type"], properties.Select(p => p.Key));
        Assert.Equal(["personal"], properties[0].Values);
    }

    [Fact]
    public void An_extension_key_keeps_its_spelling_and_a_list_item_without_a_key_is_dropped()
    {
        var properties = MetadataReader.ReadProperties("""
            - stray
            ext.tend-brain.Filed: 2026-10-02
            Type: book
            """);

        Assert.Equal(["ext.tend-brain.Filed", "type"], properties.Select(p => p.Key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void An_empty_block_has_no_properties(string? body) =>
        Assert.Empty(MetadataReader.ReadProperties(body));
}
