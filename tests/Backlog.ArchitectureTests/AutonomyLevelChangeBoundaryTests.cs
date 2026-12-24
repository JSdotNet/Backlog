using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Only the person's click raises a repository's autonomy level (local ADR 0094 §24): no MCP
/// tool changes one. The level changes through the Factory's <c>IAutonomyLevelChanges</c> alone,
/// and the tab's <c>RaiseAutonomy</c> and <c>LowerAutonomy</c> use cases over it, so no source file
/// that declares an MCP tool may name it, those use cases, the class behind it, or the store that
/// writes the record. Reading the record through <c>IFactoryAutonomy</c> stays allowed:
/// the sequencer's <c>get_configuration</c> is to answer it.
/// </summary>
public sealed class AutonomyLevelChangeBoundaryTests
{
    private static readonly Regex LevelWriter = new(
        @"\b(IAutonomyLevelChanges|RaiseAutonomy|LowerAutonomy|FactoryAutonomy|IFactoryAutonomyStore|FactoryAutonomyStore)\b",
        RegexOptions.CultureInvariant);

    [Fact]
    public void No_mcp_tool_changes_an_autonomy_level()
    {
        var src = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src"));
        var tools = src
            .EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(file => (file, text: File.ReadAllText(file.FullName)))
            .Where(source => source.text.Contains("McpServerTool", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(tools);

        var offenders = tools
            .Where(source => LevelWriter.IsMatch(source.text))
            .Select(source => Path.GetRelativePath(Repository.Root.FullName, source.file.FullName))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These MCP tool sources reach the autonomy level change, which only the person's click with "
            + "Windows Hello may make (local ADR 0094 §24):\n" + string.Join('\n', offenders));
    }

    /// <summary>The rule above reads a tool that names the level change as an offender, and one
    /// that only reads the record as none.</summary>
    [Theory]
    [InlineData("var changes = sp.GetRequiredService<IAutonomyLevelChanges>();", true)]
    [InlineData("new FactoryAutonomy(store, facts, consent)", true)]
    [InlineData("store.Update(alias, held => held with { Level = AutonomyLevel.Dark }); // IFactoryAutonomyStore", true)]
    [InlineData("ICommandHandler<RaiseAutonomy.Command, AutonomyChangeResult> raise", true)]
    [InlineData("var record = autonomy.Get(alias); // IFactoryAutonomy", false)]
    [InlineData("public async Task RaiseAsync() { }", false)]
    public void The_rule_tells_a_level_writer_from_a_reader(string source, bool offends)
    {
        Assert.Equal(offends, LevelWriter.IsMatch(source));
    }
}
