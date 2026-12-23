using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Every <c>RuleAdapter&lt;,&gt;</c> — what a <c>[Rule&lt;T&gt;]</c> on a command or a form asks —
/// has a <c>[ProofFact]</c> that names it and the id of the rule its guard declares (local ADRs
/// 0079 §4 and 0085 §13). An adapter that maps the wrong field, or never judges, still compiles and
/// passes every command; only a proof that turns red with the rule knocked out shows it asks.
///
/// <para>A source scan over the whole of <c>src/</c>, so an adapter in an assembly no
/// <c>RuleCoverageGate</c> names is found too.</para>
/// </summary>
public partial class RuleAdapterProofTests
{
    private static readonly string Source = TextUnder("src", ".cs", ".razor");

    private static readonly string Tests = TextUnder("tests", ".cs");

    [Fact]
    public void Every_rule_adapter_has_a_proof_for_its_rule()
    {
        var adapters = Adapters().ToList();
        Assert.NotEmpty(adapters);

        var proved = ProofNamingAnAdapter().Matches(Tests)
            .Select(proof => (Adapter: proof.Groups["adapter"].Value, Rule: IdOf(proof.Groups["id"].Value)))
            .ToHashSet();

        var unproved = adapters.Where(adapter => !proved.Contains(adapter)).ToList();

        Assert.True(
            unproved.Count == 0,
            "These rule adapters have no proof. Give each a [ProofFact(\"<its rule's id>\", Adapter = typeof(<the adapter>))] "
            + "that validates a command or form the rule refuses:\n"
            + string.Join('\n', unproved.Select(adapter => $"{adapter.Adapter} asks {adapter.Rule}")));
    }

    /// <summary>A proof names its adapter by its short name, so two adapters of one name would
    /// share one proof.</summary>
    [Fact]
    public void No_two_rule_adapters_share_a_name()
    {
        var shared = Adapters().GroupBy(adapter => adapter.Adapter).Where(group => group.Count() > 1).Select(group => group.Key).ToList();

        Assert.True(shared.Count == 0, "These rule adapter names are declared more than once: " + string.Join(", ", shared));
    }

    private static IEnumerable<(string Adapter, string Rule)> Adapters() =>
        AdapterDeclaration().Matches(Source).Select(declared =>
        {
            var adapter = declared.Groups["adapter"].Value;
            Assert.False(
                declared.Groups["open"].Success,
                $"{adapter} is generic or abstract, so no proof can name what it asks. Derive each adapter from RuleAdapter<,> itself.");

            var next = ClassDeclaration().Match(Source, declared.Index + declared.Length);
            var guard = GuardAsked().Match(Source, declared.Index, (next.Success ? next.Index : Source.Length) - declared.Index);
            Assert.True(guard.Success, $"{adapter} does not say which guard it asks as 'Guard => <Rules>.<Guard>;'.");
            return (adapter, GuardId(guard.Groups["type"].Value, guard.Groups["guard"].Value));
        });

    /// <summary>The id the guard <paramref name="type"/>.<paramref name="guard"/> is declared with.</summary>
    private static string GuardId(string type, string guard)
    {
        var declaredIn = Regex.Match(Source, $@"\b(?:class|record|struct)\s+{type}\b");
        Assert.True(declaredIn.Success, $"No type {type} declares the guard {guard}.");

        var declaration = new Regex($@"\b{guard}\s*=\s*Rule\.Guard<.*?>\(\s*(?<id>""[^""]+""|[\w.]+)\s*,", RegexOptions.Singleline)
            .Match(Source, declaredIn.Index);
        Assert.True(declaration.Success, $"{type} declares no guard {guard}.");
        return IdOf(declaration.Groups["id"].Value);
    }

    /// <summary>The rule id <paramref name="written"/> says: a literal, or a constant that holds one.</summary>
    private static string IdOf(string written)
    {
        if (written.StartsWith('"')) return written.Trim('"');

        var name = written[(written.LastIndexOf('.') + 1)..];
        var constant = Regex.Match(Source, $@"\bconst\s+string\s+{name}\s*=\s*""(?<id>[^"".]+\.[^"".]+\.[^"".]+)""");
        Assert.True(constant.Success, $"{written} is no constant that holds a rule id.");
        return constant.Groups["id"].Value;
    }

    private static string TextUnder(string folder, params string[] extensions) =>
        string.Join('\n', Repository.SourceFilesUnder(new DirectoryInfo(Path.Combine(Repository.Root.FullName, folder)), extensions)
            .SelectMany(file => File.ReadLines(file.FullName))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    [GeneratedRegex(@"(?<open>\babstract\s+(?:partial\s+)?)?\bclass\s+(?<adapter>\w+)\s*(?<open><[^>]*>)?\s*(?:\([^)]*\))?\s*:\s*(?:[\w.]+\.)?RuleAdapter<")]
    private static partial Regex AdapterDeclaration();

    [GeneratedRegex(@"\bclass\s+\w+")]
    private static partial Regex ClassDeclaration();

    [GeneratedRegex(@"\bGuard\s*=>\s*(?:[\w.]+\.)?(?<type>\w+)\.(?<guard>\w+)\s*;")]
    private static partial Regex GuardAsked();

    [GeneratedRegex(@"\[ProofFact\(\s*(?<id>""[^""]+""|[\w.]+)\s*,\s*Adapter\s*=\s*typeof\((?:[\w.]+\.)?(?<adapter>\w+)\)\s*\)\]")]
    private static partial Regex ProofNamingAnAdapter();
}
