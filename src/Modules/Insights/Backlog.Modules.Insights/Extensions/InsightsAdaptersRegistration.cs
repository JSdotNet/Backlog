using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.Claude;
using Backlog.Modules.Insights.FileSystem;
using Backlog.Modules.Insights.GitHub;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Extensions;

/// <summary>
/// Wires the adapters that answer the Insights module's ports, from GitHub, Anthropic and the
/// Sessions, Work and Devbook contexts, apart from <c>AddInsightsModule()</c>. Call it after
/// registering the clients they hold:
/// <c>IGitHubActivityClient</c>, <c>IGitHubActivityBaselineClient</c>,
/// <c>IGitHubIdentityClient</c>, <c>IGitHubBillingClient</c>, <c>IGitHubClient</c>,
/// <c>GitHubSettingsStore</c>, <c>IClaudeUsageClient</c>, <c>ClaudeSettingsStore</c>
/// (and <c>IClaudeCodeUsageCache</c> when the host composes one).
/// </summary>
/// <remarks>Decision: local ADR 0085 §8</remarks>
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
        // The AI providers page's accounts, over the same Claude settings file the spend
        // source reads (local ADR 0085 §5); the probe is optional, as the page's Test is.
        services.AddSingleton<IClaudeAccounts>(sp => new ClaudeAccounts(
            sp.GetRequiredService<Backlog.Infrastructure.Claude.ClaudeSettingsStore>(),
            sp.GetService<Backlog.Infrastructure.Claude.IClaudeAccountProbe>()));

        services.AddSingleton<IAssistantSessionSource, AgentSessionAssistantSessionSource>();
        services.AddSingleton<IAssistantActivitySource, AgentActivityAssistantActivitySource>();

        // Scoped, unlike the two above: the backlog handler it reads (ListTasks) is scoped,
        // and a singleton holding it would be the captive dependency the roadmap's
        // adapters are scoped to avoid.
        services.AddScoped<ICompletedTaskSource, TaskItemsCompletedTaskSource>();

        // Scoped for the same reason: the roadmap's planning, rollup and pace ports are
        // scoped, so this needs AddRoadmapModule(), AddWorkJoins() and
        // AddWorkAdapters() registered first.
        services.AddScoped<IPlanProgressSource, RoadmapPlanProgressSource>();

        // The hours worked, split by office hours (local ADR 0096 §11): a singleton over
        // singletons — the activity source, the working week, the clock and the feature
        // switches — as Work's actual hours over the same stretches is. Each is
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
