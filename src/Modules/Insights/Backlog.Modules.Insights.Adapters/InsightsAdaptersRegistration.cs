using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Insights.Adapters.AzureFoundry;
using Backlog.Modules.Insights.Adapters.Claude;
using Backlog.Modules.Insights.Adapters.GitHub;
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

        return services;
    }
}
