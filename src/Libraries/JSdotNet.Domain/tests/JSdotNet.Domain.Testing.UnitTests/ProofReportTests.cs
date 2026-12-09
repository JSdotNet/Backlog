using System.Text.Json;
using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>
/// Every rule-off case records its verdict, and the report holds one row per rule with the
/// worst verdict its proving tests reached, as <c>TestResults/rule-proofs.json</c>.
/// </summary>
[Collection(ProofHarnessCollection.Name)]
public class ProofReportTests
{
    private const string Limit = "sample.counter.stays-under-limit";

    [Fact]
    public void Should_WriteOneRowPerRule_When_CasesAreRecorded()
    {
        using var folder = new TemporaryFolder();
        var report = new ProofReport(Path.Combine(folder.Path, "TestResults", ProofReport.FileName));

        report.Record(new ProofRecord(Limit, "Sample.CounterProofs.B", ProofVerdict.Proven, TimeSpan.FromMilliseconds(250)));
        report.Record(new ProofRecord(Limit, "Sample.CounterProofs.A", ProofVerdict.Vacuous, TimeSpan.FromMilliseconds(500)));
        report.Record(new ProofRecord("sample.counter.name-is-set", "Sample.CounterProofs.C", ProofVerdict.Proven, TimeSpan.FromSeconds(1)));

        using var json = JsonDocument.Parse(File.ReadAllText(report.Path!));
        var root = json.RootElement;
        Assert.Equal(ProofReport.SchemaVersion, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(3, root.GetProperty("ruleOffCases").GetInt32());
        Assert.Equal(1.75, root.GetProperty("ruleOffSeconds").GetDouble());

        var rules = root.GetProperty("rules").EnumerateArray().ToList();
        Assert.Equal(["sample.counter.name-is-set", Limit], rules.Select(rule => rule.GetProperty("id").GetString()));
        Assert.Equal("VACUOUS", rules[1].GetProperty("verdict").GetString());
        Assert.Equal(
            ["Sample.CounterProofs.A", "Sample.CounterProofs.B"],
            rules[1].GetProperty("tests").EnumerateArray().Select(test => test.GetProperty("name").GetString()));
        Assert.Equal("PROVEN", rules[1].GetProperty("tests")[1].GetProperty("verdict").GetString());
        Assert.Equal(0.25, rules[1].GetProperty("tests")[1].GetProperty("seconds").GetDouble());
    }

    [Fact]
    public void Should_KeepTheLatestVerdict_When_ATestIsRecordedAgain()
    {
        var report = new ProofReport(path: null);

        report.Record(new ProofRecord(Limit, "Sample.CounterProofs.A", ProofVerdict.Broken, TimeSpan.Zero));
        report.Record(new ProofRecord(Limit, "Sample.CounterProofs.A", ProofVerdict.Proven, TimeSpan.Zero));

        Assert.Equal(ProofVerdict.Proven, Assert.Single(report.Records).Verdict);
    }

    [Fact]
    public void Should_ReplaceAnEarlierRunsFile_When_TheFirstCaseIsRecorded()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, ProofReport.FileName);
        File.WriteAllText(path, """{ "rules": [ { "id": "sample.counter.from-before" } ] }""");

        new ProofReport(path).Record(new ProofRecord(Limit, "Sample.CounterProofs.A", ProofVerdict.Proven, TimeSpan.Zero));

        Assert.DoesNotContain("from-before", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Theory]
    [InlineData(new[] { ProofVerdict.Proven, ProofVerdict.Proven }, ProofVerdict.Proven)]
    [InlineData(new[] { ProofVerdict.Proven, ProofVerdict.Vacuous }, ProofVerdict.Vacuous)]
    [InlineData(new[] { ProofVerdict.Proven, ProofVerdict.Inconclusive }, ProofVerdict.Inconclusive)]
    [InlineData(new[] { ProofVerdict.Inconclusive, ProofVerdict.Miswired }, ProofVerdict.Miswired)]
    [InlineData(new[] { ProofVerdict.Miswired, ProofVerdict.Vacuous }, ProofVerdict.Vacuous)]
    [InlineData(new[] { ProofVerdict.Vacuous, ProofVerdict.Inconclusive, ProofVerdict.Miswired }, ProofVerdict.Vacuous)]
    [InlineData(new[] { ProofVerdict.Vacuous, ProofVerdict.Broken, ProofVerdict.Proven }, ProofVerdict.Broken)]
    public void Should_TakeTheWorstVerdict_When_ARuleHasSeveralProofs(ProofVerdict[] verdicts, ProofVerdict expected) =>
        Assert.Equal(expected, ProofReport.Combine(verdicts));

    [Fact]
    public async Task Should_RecordTheVerdictAndTheTest_When_ARuleOffCaseFinishes()
    {
        var report = new ProofReport(path: null);

        await ProofHarness.RunAsync(nameof(CounterProofFixture.Should_TakeTheName_When_TheCounterIsRenamed), report);

        var record = Assert.Single(report.Records);
        Assert.Equal("sample.counter.name-is-set", record.RuleId);
        Assert.Equal(
            $"{typeof(CounterProofFixture).FullName}.{nameof(CounterProofFixture.Should_TakeTheName_When_TheCounterIsRenamed)}",
            record.Test);
        Assert.Equal(ProofVerdict.Vacuous, record.Verdict);
        Assert.True(record.Duration > TimeSpan.Zero);
    }

    [Fact]
    public void Should_KeepTheVerdict_When_TheFileCannotBeWritten()
    {
        using var folder = new TemporaryFolder();
        // A folder where the file should be: the write fails, the record stays.
        var path = Directory.CreateDirectory(Path.Combine(folder.Path, ProofReport.FileName)).FullName;
        var report = new ProofReport(path);

        report.Record(new ProofRecord(Limit, "Sample.CounterProofs.A", ProofVerdict.Proven, TimeSpan.Zero));

        Assert.Equal(ProofVerdict.Proven, Assert.Single(report.Records).Verdict);
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rule-proofs-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
