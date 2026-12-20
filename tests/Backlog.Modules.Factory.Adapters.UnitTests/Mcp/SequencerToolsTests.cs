using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Factory.Adapters.Mcp;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Mcp;

/// <summary>
/// The sequencer tools as a caller sees them (local ADR 0094 §25): the schema the SDK builds from
/// each method, as <c>tools/list</c> would carry it, and the notice each write names.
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

    /// <summary><c>decide_gate</c> under a project manager's grant (local ADR 0094 §17) decides as that
    /// repository's project manager; any other caller records the session's words.</summary>
    [Fact]
    public void A_caller_bound_to_a_repository_decides_as_its_project_manager()
    {
        var bound = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, " JSdotNet/Backlog ")], "grant"));
        var unbound = new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope", "factory:sequence")], "grant"));
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, "JSdotNet/Backlog")]));

        Assert.Equal("JSdotNet/Backlog", SequencerTools.DeciderOf(bound).ProjectManagerOf);
        Assert.False(SequencerTools.DeciderOf(unbound).IsProjectManager);
        Assert.False(SequencerTools.DeciderOf(anonymous).IsProjectManager);
        Assert.False(SequencerTools.DeciderOf(null).IsProjectManager);
    }

    /// <summary><c>decide_gate</c> takes the request for its caller and never names it in its
    /// schema; <c>list_held_gates</c> takes the repository alone.</summary>
    [Fact]
    public void Decide_gate_hides_its_caller_and_list_held_gates_takes_the_repository()
    {
        var decide = Schema(SequencerTools.DecideGate).GetProperty("properties").EnumerateObject().Select(property => property.Name);
        var held = Schema(SequencerTools.ListHeldGates);

        Assert.DoesNotContain("request", decide);
        Assert.Equal(["repository"], held.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    /// <summary><c>decide_gate</c> takes the provider and model that judged a project manager's
    /// decision as two optional arguments (local ADR 0094 §17), named nowhere as required.</summary>
    [Fact]
    public void Decide_gate_takes_an_optional_provider_and_model()
    {
        var schema = Schema(SequencerTools.DecideGate);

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

        var judged = SequencerTools.DeciderOf(bound, " openai ", "gpt-6");
        Assert.Equal(("JSdotNet/Backlog", "openai", "gpt-6"), (judged.ProjectManagerOf, judged.Provider, judged.Model));

        var unnamed = SequencerTools.DeciderOf(bound, null, " ");
        Assert.Equal(((string?)null, (string?)null), (unnamed.Provider, unnamed.Model));

        var session = SequencerTools.DeciderOf(null, "openai", "gpt-6");
        Assert.Equal((false, (string?)null, (string?)null), (session.IsProjectManager, session.Provider, session.Model));
    }

    private static JsonElement Schema(string name) => Tool(name).InputSchema;

    private static ModelContextProtocol.Protocol.Tool Tool(string name) =>
        typeof(SequencerTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name == name)
            .Select(method => McpServerTool.Create(method, _ => throw new InvalidOperationException("The schema alone is read.")).ProtocolTool)
            .Single();
}
