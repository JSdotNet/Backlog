using Backlog.SharedKernel.Devbook;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// The words a reference reads as in prose, where the path alone was all a reader
/// saw: <c>.devbook/architecture/12-glossary.md#terms</c> is mostly punctuation, and
/// what it says is "the Terms section of the Glossary". The path stays the
/// reference's <see cref="DevbookReference.Raw"/>, which is the tooltip.
/// </summary>
public class DevbookReferenceNameTests
{
    [Theory]
    [InlineData(".devbook/architecture/12-glossary.md#terms", "Glossary › Terms")]
    [InlineData(".devbook/architecture/01-introduction-and-goals.md#quality-goals", "Introduction and goals › Quality goals")]
    [InlineData(".arc42/03-context-and-scope.md", "Context and scope")]
    [InlineData(".devbook/design/typography-and-layout.md#spacing-scale", "Typography and layout › Spacing scale")]
    public void A_reference_reads_as_its_file_and_section_in_words(string raw, string expected) =>
        Assert.Equal(expected, DevbookReference.ParseDevbookPath(raw)!.Name);

    [Theory]
    [InlineData(".arc42/adr/0013-agent-skills.md", "Agent skills")]
    [InlineData(".arc42/09_architecture_decisions.md", "Architecture decisions")]
    [InlineData(".arc42/2.1-scope.md", "Scope")]
    public void The_ordering_number_a_file_name_carries_is_not_part_of_its_name(string raw, string expected) =>
        Assert.Equal(expected, DevbookReference.ParseDevbookPath(raw)!.Name);

    [Theory]
    [InlineData(".domain/sessions/domain.md#invariants", "Sessions › Invariants")]
    [InlineData(".devbook/domain/work/domain.md", "Work")]
    [InlineData(".devbook/domain/work/index.md#goals", "Work › Goals")]
    [InlineData(".devbook/tech/dotnet/README.md", "Dotnet")]
    public void A_file_named_for_its_kind_reads_as_the_folder_it_belongs_to(string raw, string expected) =>
        // Every bounded context keeps a domain.md, so the file name alone would
        // make two references to two contexts read the same.
        Assert.Equal(expected, DevbookReference.ParseDevbookPath(raw)!.Name);

    [Fact]
    public void A_kind_file_at_the_root_of_its_folder_keeps_its_own_name() =>
        Assert.Equal("Domain", DevbookReference.ParseDevbookPath(".devbook/domain/domain.md")!.Name);

    [Fact]
    public void A_file_that_is_only_a_number_keeps_the_number_rather_than_reading_as_nothing() =>
        Assert.Equal("05", DevbookReference.ParseDevbookPath(".arc42/05.md")!.Name);

    [Fact]
    public void The_path_stays_whole_for_the_tooltip()
    {
        var reference = DevbookReference.ParseDevbookPath(".devbook/architecture/12-glossary.md#terms")!;

        Assert.Equal(".devbook/architecture/12-glossary.md#terms", reference.Raw);
    }
}
