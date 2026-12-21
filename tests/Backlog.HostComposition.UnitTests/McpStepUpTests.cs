extern alias DesktopHarness;

using System.Net.Http.Headers;
using System.Net.Http.Json;

using Backlog.Desktop.UI.Extensions;
using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Adapters.Goals.Sqlite;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.Tests;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Windows Hello before a <c>work:admin</c> tool runs (local ADR 0093 §17), over the real
/// endpoint: the call waits for the person, runs when they confirm, and is refused — with
/// nothing changed and the refusal audited — when they cancel or nothing can ask. A
/// <c>work:write</c> tool, <c>transition</c> to Done among them, asks nothing, and neither
/// does the web harness's own caller (§20).
/// <para>
/// A grant's principal is put on the request from a header, as <see cref="McpScopeGateTests"/>
/// does, and the harness's <see cref="IUserConsent"/> is replaced by one that answers as told.
/// </para>
/// </summary>
public sealed class McpStepUpTests
{
    private const string ScopesHeader = "X-Test-Scopes";

    private const string TestGrant = "Test grant (g_test0000000000000)";

    /// <summary>Every tool <c>work:admin</c> serves: each one asks.</summary>
    public static TheoryData<string> AdminTools => [.. McpToolScopes.All
        .Where(pair => pair.Value == McpScopes.WorkAdmin)
        .Select(pair => pair.Key)];

    /// <summary>What each admin tool itself answers to the theories' call, so a call the step-up
    /// let through is told apart from one it refused: an unknown goal for <c>delete_goal</c>, and
    /// the <c>settled</c> list only a clear that ran answers for <c>clear_notifications</c> — never
    /// a refusal, whose message names no such property. The payload rides as text, its quotes
    /// written as <c>\u0022</c>. A <c>work:admin</c> tool missing here fails the theories until
    /// its answer is named.</summary>
    private static readonly Dictionary<string, string> OwnAnswer = new(StringComparer.Ordinal)
    {
        ["delete_goal"] = "goal_not_found",
        ["clear_notifications"] = "\\u0022settled\\u0022:[",
    };

    [Theory]
    [MemberData(nameof(AdminTools))]
    public async Task A_confirmed_admin_tool_runs_after_the_prompt(string tool)
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Verified);
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit, consent);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, tool, [McpScopes.WorkAdmin], new { id = Guid.NewGuid() });

        // The tool itself answered, so the step-up let the call through.
        Assert.DoesNotContain("Windows Hello", body, StringComparison.Ordinal);
        Assert.Contains(OwnAnswer[tool], body, StringComparison.Ordinal);
        var prompt = Assert.Single(consent.Prompts);
        Assert.Contains(TestGrant, prompt, StringComparison.Ordinal);
        Assert.Contains(tool, prompt, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(AdminTools))]
    public async Task A_cancelled_prompt_refuses_the_admin_tool(string tool)
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Declined);
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit, consent);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, tool, [McpScopes.WorkAdmin], new { id = Guid.NewGuid() });

        Assert.Contains("needs Windows Hello on the desktop, and it was cancelled", body, StringComparison.Ordinal);
        Assert.DoesNotContain(OwnAnswer[tool], body, StringComparison.Ordinal);
        Assert.Single(consent.Prompts);
        var call = Assert.Single(audit.Records);
        Assert.Equal(McpCallOutcome.Refused, call.Outcome);
        Assert.Equal(TestGrant, call.Caller);
    }

    [Theory]
    [MemberData(nameof(AdminTools))]
    public async Task An_unavailable_prompt_refuses_the_admin_tool(string tool)
    {
        var consent = new ScriptedConsent(UserConsentOutcome.NotAvailable);
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit, consent);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, tool, [McpScopes.WorkAdmin], new { id = Guid.NewGuid() });

        Assert.Contains("needs Windows Hello on the desktop, and it is not available here", body, StringComparison.Ordinal);
        Assert.DoesNotContain(OwnAnswer[tool], body, StringComparison.Ordinal);
        Assert.Equal(McpCallOutcome.Refused, Assert.Single(audit.Records).Outcome);
    }

    /// <summary>The five minutes one confirmation holds cover the person's own acts at the
    /// desk, never an agent's call: two calls in a row through the desktop's remembering
    /// consent each ask.</summary>
    [Fact]
    public async Task An_admin_tool_asks_every_time_even_within_a_remembered_confirmation()
    {
        var inner = new ScriptedConsent(UserConsentOutcome.Verified);
        var consent = new RememberedUserConsent(inner);
        await using var harness = new Harness(new RecordingAuditLog(), consent);
        using var client = harness.CreateClient();

        await CallToolAsync(client, "delete_goal", [McpScopes.WorkAdmin], new { id = Guid.NewGuid() });
        await CallToolAsync(client, "delete_goal", [McpScopes.WorkAdmin], new { id = Guid.NewGuid() });

        Assert.Equal(2, inner.Prompts.Count);
    }

    [Fact]
    public async Task A_transition_asks_for_nothing()
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Declined);
        await using var harness = new Harness(new RecordingAuditLog(), consent);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "transition", [McpScopes.WorkWrite], new { id = Guid.NewGuid(), status = "done" });

        Assert.DoesNotContain("Windows Hello", body, StringComparison.Ordinal);
        Assert.Empty(consent.Prompts);
    }

    [Fact]
    public async Task The_harness_caller_asks_for_nothing()
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Declined);
        await using var harness = new Harness(new RecordingAuditLog(), consent);
        using var client = harness.CreateClient();

        // No test principal: the harness's own, which keeps no step-up.
        var body = await CallToolAsync(client, "delete_goal", null, new { id = Guid.NewGuid() });

        Assert.DoesNotContain("Windows Hello", body, StringComparison.Ordinal);
        Assert.Contains("goal_not_found", body, StringComparison.Ordinal);
        Assert.Empty(consent.Prompts);
    }

    [Fact]
    public async Task A_confirmed_delete_goal_leaves_a_revision_with_the_goal_before_it()
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Verified);
        await using var harness = new Harness(new RecordingAuditLog(), consent);
        using var client = harness.CreateClient();
        var goals = harness.Services.GetRequiredService<RootedSqliteGoalRepository>();

        var goal = Assert.IsType<Ok<Goal>>(Goal.Create(new GoalId(Guid.NewGuid()), "Ship the journal", "Every write restorable", null).Value).Value;
        await goals.SaveAsync(goal, goal.Version, TestContext.Current.CancellationToken);

        var body = await CallToolAsync(client, "delete_goal", [McpScopes.WorkAdmin], new { id = goal.Id.Value });

        Assert.DoesNotContain("Windows Hello", body, StringComparison.Ordinal);
        Assert.DoesNotContain("goal_not_found", body, StringComparison.Ordinal);
        Assert.Single(consent.Prompts);
        Assert.Null(await goals.GetAsync(goal.Id, TestContext.Current.CancellationToken));

        // The tombstone was written under the agent's change set, and the revision it
        // left keeps the goal as it stood before the call.
        var revision = Assert.Single(
            await JournalRows.ReadAsync(goals.DatabasePath, TestContext.Current.CancellationToken),
            row => row.DocumentKind == "goal" && row.DocumentId == goal.Id.ToString() && row.ActorKind == "agent");
        Assert.NotNull(revision.Before);
        Assert.Contains("Ship the journal", revision.Before, StringComparison.Ordinal);
        Assert.Contains("Every write restorable", revision.Before, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_admin_tools_ask_and_never_for_the_harness()
    {
        var grant = McpScopePolicies.Static(TestGrant, McpScopes.Grantable);

        Assert.True(McpStepUp.Requires("delete_goal", grant));
        Assert.True(McpStepUp.Requires("clear_notifications", grant));
        Assert.False(McpStepUp.Requires("transition", grant));
        Assert.False(McpStepUp.Requires("delete_goal", McpScopePolicies.HarnessCaller));
        Assert.False(McpStepUp.Requires(null, grant));
    }

    private static async Task<string> CallToolAsync(HttpClient client, string name, IReadOnlyList<string>? scopes, object arguments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name, arguments }
            })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (scopes is not null) request.Headers.Add(ScopesHeader, string.Join(' ', scopes));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{name} answered {(int)response.StatusCode}. Body:\n{body}");

        return body;
    }

    private sealed class Harness(IMcpAuditLog audit, IUserConsent consent) : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IAppFeatureSettings>(new EveryFeature());
                services.AddSingleton(audit);
                services.AddSingleton(consent);
                services.AddSingleton<IStartupFilter, TestPrincipal>();
            });
        }
    }

    /// <summary>Puts a principal holding the header's scopes on the request, first in the
    /// pipeline, the way the desktop listener puts a grant's on after its token checks out.</summary>
    private sealed class TestPrincipal : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext context, RequestDelegate inner) =>
            {
                if (context.Request.Headers.TryGetValue(ScopesHeader, out var scopes))
                {
                    context.User = McpScopePolicies.Static(
                        TestGrant,
                        scopes.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
                }

                await inner(context);
            });

            next(app);
        };
    }

    /// <summary>Every group listed, so the tools here are reached whatever the harness's defaults.</summary>
    private sealed class EveryFeature : IAppFeatureSettings
    {
        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "(replaced for this test)";

        public bool IsEnabled(string key) => true;

        public string? SetEnabled(string key, bool enabled)
        {
            Changed?.Invoke();
            return null;
        }
    }

    /// <summary>A consent that answers as told and keeps every prompt it was shown.</summary>
    private sealed class ScriptedConsent(UserConsentOutcome outcome) : IUserConsent
    {
        private readonly List<string> _prompts = [];

        public IReadOnlyList<string> Prompts
        {
            get
            {
                lock (_prompts) return [.. _prompts];
            }
        }

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default)
        {
            lock (_prompts) _prompts.Add(message);
            return Task.FromResult(outcome);
        }

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            VerifyAsync(message, cancellationToken);
    }

    private sealed class RecordingAuditLog : IMcpAuditLog
    {
        private readonly List<McpAuditRecord> _records = [];

        public event Action? Changed;

        public IReadOnlyList<McpAuditRecord> Records
        {
            get
            {
                lock (_records) return [.. _records];
            }
        }

        public Task AppendAsync(McpAuditRecord record, CancellationToken cancellationToken = default)
        {
            lock (_records) _records.Add(record);
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<McpAuditRecord>> LatestAsync(int count, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<McpAuditRecord>>([.. Records.Reverse().Take(count)]);
    }
}
