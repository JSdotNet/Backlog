using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem;

/// <summary>
/// <see cref="DevbookEvidence.RunFolder"/>: which published run on the evidence ref is a
/// journey's — the run folder's path kept under <c>journeys/</c>, or its tail.
/// </summary>
public sealed class DevbookEvidenceTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "evidence-root"));

    private static DevbookEvidence Evidence(params string[] files) =>
        new("backlog", DevbookEvidence.DefaultRef, "3f9c2e1aa0", Root, files);

    private static string Full(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public void A_run_published_at_its_repository_path_is_the_journey_s()
    {
        var evidence = Evidence("3f9c2e1/manifest.json", "3f9c2e1/journeys/.devbook/domain/work/scenarios/fill/run.json");

        Assert.Equal(Full("3f9c2e1/journeys/.devbook/domain/work/scenarios/fill"), evidence.RunFolder(".devbook/domain/work/scenarios/fill"));
        Assert.Equal("3f9c2e1", evidence.ShortCommit);
    }

    /// <summary>A run that kept only the scenarios file's stem and the journey still
    /// matches; a longer kept path wins over a shorter one.</summary>
    [Fact]
    public void A_kept_tail_matches_and_the_longest_match_wins()
    {
        var tail = Evidence("abc/journeys/scenarios/fill/run.json");
        Assert.Equal(Full("abc/journeys/scenarios/fill"), tail.RunFolder(".devbook/domain/work/scenarios/fill"));

        var both = Evidence("abc/journeys/scenarios/fill/run.json", "abc/journeys/work/scenarios/fill/run.json");
        Assert.Equal(Full("abc/journeys/work/scenarios/fill"), both.RunFolder(".devbook/domain/work/scenarios/fill"));
    }

    [Theory]
    [InlineData("abc/journeys/.devbook/domain/billing/scenarios/fill/run.json")]
    [InlineData("abc/journeys/fill/run.json")]
    [InlineData("abc/.devbook/domain/work/scenarios/fill/run.json")]
    [InlineData("abc/journeys/.devbook/domain/work/scenarios/fill/shot.png")]
    public void Anything_else_is_no_run_of_the_journey(string file) =>
        Assert.Null(Evidence(file).RunFolder(".devbook/domain/work/scenarios/fill"));

    [Fact]
    public void A_path_outside_the_evidence_has_no_relative_path()
    {
        var evidence = Evidence();

        Assert.Equal("abc/journeys/x.png", evidence.Relative(Full("abc/journeys/x.png")));
        Assert.Null(evidence.Relative(Path.Combine(Root, "..", "elsewhere.png")));
    }
}
