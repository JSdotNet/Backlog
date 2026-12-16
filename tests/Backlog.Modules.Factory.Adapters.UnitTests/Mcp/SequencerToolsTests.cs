using System.Reflection;
using Backlog.Modules.Factory.Adapters.Mcp;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Mcp;

/// <summary>
/// The sequencer tools as a caller sees them (local ADR 0081 §4): the schema the SDK builds from
/// each method, as <c>tools/list</c> would carry it, and the notice each write names.
/// </summary>
public sealed class SequencerToolsTests
{
    /// <summary>The configuration is per repository, so <c>get_configuration</c> declares no
    /// <c>entryId</c>: one the delivery-backlog proxy forwards is an argument the schema does not
    /// name, which the argument check leaves to the binder and the binder ignores. The commit is
    /// optional: without it the tip is read.</summary>
    [Fact]
    public void Get_configuration_declares_the_repository_and_an_optional_commit()
    {
        var schema = Tool(SequencerTools.GetConfiguration).InputSchema;

        Assert.Equal(["repository", "commit"], schema.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(["repository"], schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    /// <summary>Every sequencer write names where the person sees the run, and that no notice is
    /// raised for it.</summary>
    [Fact]
    public void Every_sequencer_write_names_where_the_run_shows()
    {
        var writes = FactoryMcpTools.Tools.RefreshNotices;

        Assert.Equal([SequencerTools.CompleteStep, SequencerTools.DecideGate, SequencerTools.WaitGate], writes.Keys.Order(StringComparer.Ordinal));
        Assert.All(writes.Values, notice =>
        {
            Assert.StartsWith("None raised", notice, StringComparison.Ordinal);
            Assert.Contains("Sessions pane", notice, StringComparison.Ordinal);
            Assert.Contains("Factory map", notice, StringComparison.Ordinal);
        });
    }

    private static ModelContextProtocol.Protocol.Tool Tool(string name) =>
        typeof(SequencerTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name == name)
            .Select(method => McpServerTool.Create(method, _ => throw new InvalidOperationException("The schema alone is read.")).ProtocolTool)
            .Single();
}
