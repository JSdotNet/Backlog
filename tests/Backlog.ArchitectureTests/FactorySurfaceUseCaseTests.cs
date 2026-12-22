using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Factory tab sends the module's use cases (local ADR 0085 §6) rather than call its ports:
/// it may ask the container whether the host keeps a store behind them, but holds none of
/// <c>IFactoryConfigurations</c>, <c>IFactoryAutonomy</c>, <c>IAutonomyLevelChanges</c> or
/// <c>IFactoryPauses</c>, so every read and write goes through a handler and its pipeline.
/// </summary>
public sealed class FactorySurfaceUseCaseTests
{
    private static readonly Regex HoldsAPort = new(
        @"(@inject\s+|private\s+|var\s+\w+\s*=\s*Services\.GetService<|[(,]\s*)(?<port>IFactoryConfigurations|IFactoryAutonomy|IAutonomyLevelChanges|IFactoryPauses)\b",
        RegexOptions.Compiled);

    private static readonly Regex SendsAUseCase = new(@"\b(ICommandHandler|IQueryHandler)<\w+\.(Command|Query),", RegexOptions.Compiled);

    [Fact]
    public void The_factory_tab_sends_the_use_cases_rather_than_hold_a_port()
    {
        var screens = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Modules", "Factory", "Backlog.Modules.Factory.UI"));
        var offenders = new List<string>();
        var sending = 0;

        foreach (var file in Repository.SourceFilesUnder(screens, ".razor", ".cs"))
        {
            var text = File.ReadAllText(file.FullName);
            sending += SendsAUseCase.Matches(text).Count;

            foreach (Match held in HoldsAPort.Matches(text))
                offenders.Add($"{Repository.RelativePath(file)}: {held.Groups["port"].Value}");
        }

        Assert.True(sending >= 12, $"Only {sending} Factory use cases are sent from the tab; the rule would pass on nothing.");
        Assert.True(
            offenders.Count == 0,
            "A Factory screen holds a port; send the use case from Backlog.Modules.Factory.Contracts instead:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>The rule reads a held port as an offender and a presence check as none.</summary>
    [Theory]
    [InlineData("    private IFactoryConfigurations? Configurations;", true)]
    [InlineData("@inject IFactoryPauses Pauses", true)]
    [InlineData("        var autonomy = Services.GetService<IFactoryAutonomy>();", true)]
    [InlineData("        if (Hosts<IFactoryConfigurations>())", false)]
    [InlineData("    private IQueryHandler<FindFactoryPause.Query, FactoryPause?>? SendFindPause;", false)]
    public void The_rule_tells_a_held_port_from_a_presence_check(string line, bool held) =>
        Assert.Equal(held, HoldsAPort.IsMatch(line));
}
