using System.Text.Json;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// The verdicts a test run reached, one row per rule, written as <see cref="FileName"/> so CI
/// can show them. Every <c>[proof: rule off]</c> case records its verdict here as it finishes,
/// and the file is rewritten whole each time, so it always holds this run's rows and no earlier
/// run's.
/// </summary>
/// <remarks>
/// A rule's verdict is the worst its proving tests reached: PROVEN only when every one is, and
/// otherwise BROKEN, then VACUOUS, then MISWIRED, then INCONCLUSIVE — devbook's proof order.
/// </remarks>
public sealed class ProofReport
{
    /// <summary>The report's file name.</summary>
    public const string FileName = "rule-proofs.json";

    /// <summary>The version of the file's shape, written as <c>schemaVersion</c>.</summary>
    public const int SchemaVersion = 1;

    private static readonly Lazy<ProofReport> DefaultReport = new(() => new ProofReport(DefaultPath));

    private readonly Lock _gate = new();
    private readonly SortedDictionary<string, SortedDictionary<string, ProofRecord>> _rules = new(StringComparer.Ordinal);

    /// <summary>Creates a report that writes to <paramref name="path"/>, or one that only collects when it is <see langword="null"/>.</summary>
    /// <param name="path">The file to write, its folder created when missing.</param>
    public ProofReport(string? path) => Path = path;

    /// <summary>
    /// The report every rule-off case writes unless told otherwise:
    /// <c>TestResults/rule-proofs.json</c> in the test project's output folder, one per test
    /// project, because each test assembly runs as its own process.
    /// </summary>
    public static ProofReport Default => DefaultReport.Value;

    /// <summary>Where <see cref="Default"/> writes.</summary>
    public static string DefaultPath => System.IO.Path.Combine(AppContext.BaseDirectory, "TestResults", FileName);

    /// <summary>The file this report writes, or <see langword="null"/> when it only collects.</summary>
    public string? Path { get; }

    /// <summary>Every recorded proof, by rule id and then test name.</summary>
    public IReadOnlyList<ProofRecord> Records
    {
        get
        {
            lock (_gate)
            {
                return [.. _rules.Values.SelectMany(tests => tests.Values)];
            }
        }
    }

    /// <summary>The verdict a rule's proving tests reached together: the worst of theirs.</summary>
    /// <param name="verdicts">The verdicts of one rule's proving tests.</param>
    public static ProofVerdict Combine(IEnumerable<ProofVerdict> verdicts)
    {
        ArgumentNullException.ThrowIfNull(verdicts);
        return verdicts.Aggregate(ProofVerdict.Proven, (worst, next) => Severity(next) > Severity(worst) ? next : worst);
    }

    /// <summary>A verdict as the report and the result message write it: PROVEN, VACUOUS, and so on.</summary>
    /// <param name="verdict">The verdict.</param>
    public static string Name(ProofVerdict verdict) => verdict switch
    {
        ProofVerdict.Proven => "PROVEN",
        ProofVerdict.Vacuous => "VACUOUS",
        ProofVerdict.Broken => "BROKEN",
        ProofVerdict.Miswired => "MISWIRED",
        ProofVerdict.Inconclusive => "INCONCLUSIVE",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, null),
    };

    /// <summary>Records one rule-off case's verdict, replacing an earlier one for the same test, and rewrites the file.</summary>
    /// <param name="record">The case's rule, test, verdict and duration.</param>
    public void Record(ProofRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        lock (_gate)
        {
            if (!_rules.TryGetValue(record.RuleId, out var tests))
            {
                _rules[record.RuleId] = tests = new SortedDictionary<string, ProofRecord>(StringComparer.Ordinal);
            }

            tests[record.Test] = record;

            if (Path is null)
            {
                return;
            }

            // The report is a view of the verdicts, not one of them: a file it cannot write
            // (a scanner holding it, a read-only folder) must not fail a test that passed.
            // The next case's write tries again.
            try
            {
                Write(Path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>The report as the file holds it.</summary>
    public string ToJson()
    {
        lock (_gate)
        {
            using var buffer = new MemoryStream();
            WriteJson(buffer);
            return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        }
    }

    private void Write(string path)
    {
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        // Written beside the target and moved over it, so a reader never sees half a file.
        var temporary = path + ".tmp";
        using (var stream = File.Create(temporary))
        {
            WriteJson(stream);
        }

        File.Move(temporary, path, overwrite: true);
    }

    private void WriteJson(Stream stream)
    {
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        var all = _rules.Values.SelectMany(tests => tests.Values).ToList();

        json.WriteStartObject();
        json.WriteNumber("schemaVersion", SchemaVersion);
        json.WriteNumber("ruleOffCases", all.Count);
        json.WriteNumber("ruleOffSeconds", Seconds(all.Sum(record => record.Duration.Ticks)));
        json.WriteStartArray("rules");
        foreach (var (ruleId, tests) in _rules)
        {
            json.WriteStartObject();
            json.WriteString("id", ruleId);
            json.WriteString("verdict", Name(Combine(tests.Values.Select(test => test.Verdict))));
            json.WriteStartArray("tests");
            foreach (var test in tests.Values)
            {
                json.WriteStartObject();
                json.WriteString("name", test.Test);
                json.WriteString("verdict", Name(test.Verdict));
                json.WriteNumber("seconds", Seconds(test.Duration.Ticks));
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static double Seconds(long ticks) => Math.Round(TimeSpan.FromTicks(ticks).TotalSeconds, 3);

    // How far a verdict is from a proof, in devbook's proof order: a red test first, then a test
    // that does not depend on the rule, then one that never reached it, then a failure that
    // proves nothing. Without a BROKEN test, a rule's row reads as devbook's weakest verdict.
    private static int Severity(ProofVerdict verdict) => verdict switch
    {
        ProofVerdict.Proven => 0,
        ProofVerdict.Inconclusive => 1,
        ProofVerdict.Miswired => 2,
        ProofVerdict.Vacuous => 3,
        ProofVerdict.Broken => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, null),
    };
}

/// <summary>What one <c>[proof: rule off]</c> case concluded.</summary>
/// <param name="RuleId">The rule the test proves.</param>
/// <param name="Test">The test, as <c>Namespace.Class.Method</c>.</param>
/// <param name="Verdict">The case's verdict.</param>
/// <param name="Duration">How long the case took, both its runs together.</param>
public sealed record ProofRecord(string RuleId, string Test, ProofVerdict Verdict, TimeSpan Duration);
