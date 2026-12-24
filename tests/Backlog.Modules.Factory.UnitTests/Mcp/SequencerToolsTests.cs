using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Factory.Mcp;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory.UnitTests.Mcp;

/// <summary>
/// The sequencer tools as a caller sees them (local ADR 0094 §25): the schema the SDK builds from
/// each use case's tool, as <c>tools/list</c> would carry it, and the notice each write names.
/// </summary>
public sealed class SequencerToolsTests
{
    /// <summary>The configuration is per repository, so <c>get_configuration</c> declares no
    /// <c>entryId</c>: one a caller sends is an argument the schema does not
    /// name, which the argument check leaves to the binder and the binder ignores. The commit is
    /// optional: without it the tip is read.</summary>
    [Fact]
    public void Get_configuration_declares_the_repository_and_an_optional_commit()
    {
        var schema = Tool(GetConfiguration.Tool.Name).InputSchema;

        Assert.Equal(["repository", "commit"], schema.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(["repository"], schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    /// <summary>Every sequencer write names where the person sees the run, and that no notice is
    /// raised for it.</summary>
    [Fact]
    public void Every_sequencer_write_names_where_the_run_shows()
    {
        var writes = FactoryMcpTools.Tools.RefreshNotices;

        Assert.Equal([CompleteStep.Tool.Name, DecideGate.Tool.Name, WaitGate.Tool.Name], writes.Keys.Order(StringComparer.Ordinal));
        Assert.All(writes.Values, notice =>
        {
            Assert.StartsWith("None raised", notice, StringComparison.Ordinal);
            Assert.Contains("Sessions pane", notice, StringComparison.Ordinal);
            Assert.Contains("Factory map", notice, StringComparison.Ordinal);
        });
    }

    /// <summary><c>decide_gate</c> under a project manager's grant (local ADR 0094 §17) decides as that
    /// repository's project manager; any other caller records the session's words.</summary>
    [Fact]
    public void A_caller_bound_to_a_repository_decides_as_its_project_manager()
    {
        var bound = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, " JSdotNet/Backlog ")], "grant"));
        var unbound = new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope", "factory:sequence")], "grant"));
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, "JSdotNet/Backlog")]));

        Assert.Equal("JSdotNet/Backlog", DecideGate.Tool.DeciderOf(bound).ProjectManagerOf);
        Assert.False(DecideGate.Tool.DeciderOf(unbound).IsProjectManager);
        Assert.False(DecideGate.Tool.DeciderOf(anonymous).IsProjectManager);
        Assert.False(DecideGate.Tool.DeciderOf(null).IsProjectManager);
    }

    /// <summary><c>decide_gate</c> takes the request for its caller and never names it in its
    /// schema; <c>list_held_gates</c> takes the repository alone.</summary>
    [Fact]
    public void Decide_gate_hides_its_caller_and_list_held_gates_takes_the_repository()
    {
        var decide = Schema(DecideGate.Tool.Name).GetProperty("properties").EnumerateObject().Select(property => property.Name);
        var held = Schema(ListHeldGates.Tool.Name);

        Assert.DoesNotContain("request", decide);
        Assert.Equal(["repository"], held.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    /// <summary><c>decide_gate</c> takes the provider and model that judged a project manager's
    /// decision as two optional arguments (local ADR 0094 §17), named nowhere as required.</summary>
    [Fact]
    public void Decide_gate_takes_an_optional_provider_and_model()
    {
        var schema = Schema(DecideGate.Tool.Name);

        Assert.Equal(
            ["runId", "gate", "decision", "note", "provider", "model"],
            schema.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(["runId", "gate", "decision"], schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    /// <summary>The provider and model are a project manager's to name; the session records the
    /// person's words, which no model judged, and omitted they stay unnamed.</summary>
    [Fact]
    public void The_provider_and_model_are_kept_for_a_project_managers_decision_only()
    {
        var bound = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, "JSdotNet/Backlog")], "grant"));

        var judged = DecideGate.Tool.DeciderOf(bound, " openai ", "gpt-6");
        Assert.Equal(("JSdotNet/Backlog", "openai", "gpt-6"), (judged.ProjectManagerOf, judged.Provider, judged.Model));

        var unnamed = DecideGate.Tool.DeciderOf(bound, null, " ");
        Assert.Equal(((string?)null, (string?)null), (unnamed.Provider, unnamed.Model));

        var session = DecideGate.Tool.DeciderOf(null, "openai", "gpt-6");
        Assert.Equal((false, (string?)null, (string?)null), (session.IsProjectManager, session.Provider, session.Model));
    }

    private static JsonElement Schema(string name) => Tool(name).InputSchema;

    private static ModelContextProtocol.Protocol.Tool Tool(string name) =>
        FactoryMcpTools.Sequencer
            .SelectMany(group => group.ToolType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name == name)
            .Select(method => McpServerTool.Create(method, _ => throw new InvalidOperationException("The schema alone is read.")).ProtocolTool)
            .Single();
}
