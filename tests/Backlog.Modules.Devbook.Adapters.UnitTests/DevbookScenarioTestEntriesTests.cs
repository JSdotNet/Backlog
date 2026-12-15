using Backlog.Modules.Devbook.Adapters.Sqlite.Building;
namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// <see cref="DevbookScenarioTestEntries"/>: the two spec shapes that derive a
/// requirement's <c>e2e</c> entry — a Playwright spec's <c>// scenario:</c> header
/// and an xUnit class marked <c>[Journey]</c> — held to the cases of the devbook
/// checker's own <c>scenario.test.mjs</c>.
/// </summary>
public sealed class DevbookScenarioTestEntriesTests
{
    private const string File = ".devbook/domain/work/scenarios.md";
    private const string Journey = File + "#set-up-and-fill-the-backlog";
    private const string PlaywrightSpec = "e2e/tests/work/set-up-and-fill-the-backlog.spec.ts";
    private const string CSharpSpec = "tests/Work.EndToEndTests/Journeys/SetUpAndFillTheBacklogJourney.cs";
    private const string Class = "Work.EndToEndTests.Journeys.SetUpAndFillTheBacklogJourney";
    private const string Attribute = $"[Journey(\"{Journey}\", \"9c41e2a0\")]";

    private static string CSharpSource(string attribute = Attribute) =>
        "using Xunit;\n\nnamespace Work.EndToEndTests.Journeys;\n\n"
        + $"/// <summary>The journey [Journey(\"{File}#not-this-one\", \"00000000\")] in a comment.</summary>\n"
        + $"{attribute}\n[Collection(\"evidence\")]\npublic sealed class SetUpAndFillTheBacklogJourney\n{{\n    [Fact]\n"
        + "    public async Task Set_up_and_fill_the_backlog() { await run.Shot(\"statuses-set-up\"); }\n}\n";

    private static string? Selector(string path, string source) =>
        DevbookScenarioTestEntries.SpecJourneys(path, source).Select(found => found.Spec.Selector).FirstOrDefault();

    [Fact]
    public void A_playwright_spec_names_its_journey_in_its_header()
    {
        var found = DevbookScenarioTestEntries.SpecJourneys(PlaywrightSpec, $"// scenario: {Journey}\n// signature: 9c41e2a0\nimport {{ test }} from \"@playwright/test\";\n");

        Assert.Equal([(Journey, new DevbookScenarioTestEntries.Spec("playwright", PlaywrightSpec))], found);
    }

    [Fact]
    public void An_xunit_class_names_its_journey_by_its_fully_qualified_name_skipping_a_commented_one()
    {
        var found = DevbookScenarioTestEntries.SpecJourneys(CSharpSpec, CSharpSource());

        Assert.Equal([(Journey, new DevbookScenarioTestEntries.Spec("dotnet", Class))], found);
    }

    [Fact]
    public void Named_arguments_are_read_and_the_address_normalized()
    {
        var found = DevbookScenarioTestEntries.SpecJourneys(CSharpSpec, CSharpSource($"[JourneyAttribute(address: \"./{Journey}\", signature: \"9C41E2A0\")]"));

        Assert.Equal([(Journey, new DevbookScenarioTestEntries.Spec("dotnet", Class))], found);
    }

    [Theory]
    [InlineData("shared attribute list")]
    [InlineData("block namespace")]
    public void The_class_is_found_in_a_shared_list_and_under_a_block_namespace(string shape)
    {
        var source = shape == "shared attribute list"
            ? CSharpSource($"[Trait(\"kind\", \"journey\"), Journey(\"{Journey}\", \"9c41e2a0\")]")
            : CSharpSource().Replace("namespace Work.EndToEndTests.Journeys;", "namespace Work.EndToEndTests.Journeys\n{", StringComparison.Ordinal) + "}\n";

        Assert.Equal(Class, Selector(CSharpSpec, source));
    }

    [Theory]
    [InlineData("namespace Work {\n namespace Journeys {\n  " + Attribute + "\n  public class Fill { }\n }\n}\n", "Work.Journeys.Fill")]
    [InlineData("namespace Work;\npublic static class Journeys\n{\n    " + Attribute + "\n    public sealed class Fill { }\n}\n", "Work.Journeys+Fill")]
    [InlineData("namespace Work;\n" + Attribute + "\npublic sealed record class Fill(string Name);\n", "Work.Fill")]
    [InlineData("namespace Work;\n" + Attribute + "\n[Trait(\"about\", \"class Decoy\")]\npublic class Fill { }\n", "Work.Fill")]
    public void A_type_is_qualified_the_way_dotnet_test_names_it(string source, string expected) =>
        Assert.Equal(expected, Selector(CSharpSpec, source));

    [Theory]
    [InlineData(CSharpSpec, "namespace Work;\npublic class Fill\n{\n    " + Attribute + "\n    public void Run() { }\n}\npublic class Later { }\n")]
    [InlineData("tests/Helpers.cs", "namespace A;\npublic class Helpers {}\n")]
    [InlineData("e2e/x.spec.ts", "import { test } from 'x';\n")]
    public void A_file_with_no_journey_on_a_type_names_none(string path, string source) =>
        Assert.Empty(DevbookScenarioTestEntries.SpecJourneys(path, source));

    [Fact]
    public void A_playwright_spec_derives_one_entry_per_part_and_an_xunit_class_one_for_every_part()
    {
        Assert.Equal(
            $"e2e:playwright:{PlaywrightSpec}#Statuses are set up",
            DevbookScenarioTestEntries.DerivedEntry(new DevbookScenarioTestEntries.Spec("playwright", PlaywrightSpec), "Statuses are set up"));
        Assert.Equal(
            $"e2e:dotnet:{Class}",
            DevbookScenarioTestEntries.DerivedEntry(new DevbookScenarioTestEntries.Spec("dotnet", Class), "Statuses are set up"));
    }
}
