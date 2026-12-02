using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Insights.Adapters.AzureFoundry;
using Backlog.Modules.Insights.Adapters.Claude;
using Backlog.Modules.Insights.Adapters.FileSystem;
using Backlog.Modules.Insights.Adapters.GitHub;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Adapters;

/// <summary>
/// Wires the adapters that answer the Insights module's ports from its providers
/// (local ADR 0074 §2): from GitHub the repository directory, the activity and its
/// baseline, the Copilot spend and the devbook drift issues; from Anthropic the
/// Claude spend; from Azure the Foundry spend.
/// </summary>
/// <remarks>
/// <para>
/// Separate from <c>AddInsightsModule()</c> on purpose. That call brings the
/// derivations; this one decides which providers are behind them, which is the
/// host's choice — and a test replaces this call rather than having to unpick it.
/// </para>
/// <para>
/// A host calls this after registering the provider clients the adapters hold —
/// <c>IGitHubActivityClient</c>, <c>IGitHubActivityBaselineClient</c>,
/// <c>IGitHubIdentityClient</c>, <c>IGitHubBillingClient</c>, <c>IGitHubClient</c>,
/// <c>GitHubSettingsStore</c>, <c>IClaudeUsageClient</c>, <c>ClaudeSettingsStore</c>
/// (and <c>IClaudeCodeUsageCache</c> when it composes one) and
/// <c>IAzureFoundryCostClient</c>. The adapters only hold those and construct none.
/// </para>
/// <para>
/// Singletons, unlike the scoped derivations above them. An adapter holds no
/// per-dashboard state — the session cache lives in the module — and the identity
/// client's one round trip is worth making once per app rather than once per
/// dashboard.
/// </para>
/// </remarks>
public static class InsightsAdaptersRegistration
{
    public static IServiceCollection AddInsightsAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IRepositoryDirectory, SettingsRepositoryDirectory>();
        services.AddSingleton<IActivitySource, GitHubActivitySource>();
        services.AddSingleton<IActivityBaselineSource, GitHubActivityBaselineSource>();
        services.AddSingleton<ICopilotSpendSource, CopilotSpendSource>();
        services.AddSingleton<IDriftIssueSource, GitHubDriftIssueSource>();
        services.AddSingleton<IClaudeSpendSource, ClaudeSpendSource>();
        services.AddSingleton<IAzureFoundrySpendSource, AzureFoundrySpendSource>();

        services.AddSingleton<IAssistantSessionSource, AgentSessionAssistantSessionSource>();
        services.AddSingleton<IAssistantActivitySource, AgentActivityAssistantActivitySource>();

        // Scoped, unlike the two above: the backlog port it reads (ITaskItems) is scoped,
        // and a singleton holding it would be the captive dependency the roadmap's
        // adapters are scoped to avoid.
        services.AddScoped<ICompletedTaskSource, TaskItemsCompletedTaskSource>();

        // Scoped for the same reason: the roadmap's planning, rollup and pace ports are
        // scoped, so this needs AddRoadmapModule(), AddWorkJoins() and
        // AddWorkAdapters() registered first.
        services.AddScoped<IPlanProgressSource, RoadmapPlanProgressSource>();

        // The hours worked, split by office hours (local ADR 0019, §7): a singleton over
        // singletons — the activity source, the working week, the clock and the feature
        // switches — as Roadmap's actual hours over the same stretches is. Each is
        // optional, so a host that composed no Sessions activity still resolves the port
        // and it answers that it cannot state the hours.
        services.AddSingleton<IHoursWorkedSource>(sp =>
            new AgentActivityHoursWorkedSource(
                sp.GetService<IAgentActivitySource>(),
                sp.GetService<IWorkingHoursSettings>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<IAppFeatureSettings>()));

        // The devbook sync verdicts, by unit, for the Drift at a glance part. A singleton
        // over the verdict store, itself a singleton; optional, so a host that composed no
        // Sessions surface still resolves the port and it answers that it keeps none.
        services.AddSingleton<IDriftUnitSource>(sp =>
            new SyncVerdictDriftUnitSource(sp.GetService<IDevbookSyncVerdicts>()));

        return services;
    }
}
