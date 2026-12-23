using System.Reflection;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.Extensions;
using Backlog.Modules.Insights.Claude;
using Backlog.Modules.Insights.FileSystem;
using Backlog.Modules.Insights.GitHub;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UnitTests;

/// <summary>
/// What a host gets for calling <c>AddInsightsAdapters()</c>: every Insights port a
/// provider answers, each a singleton, the joins with Sessions, Devbook and Work, and one
/// call to get them (local ADR 0085 §8).
/// </summary>
public sealed class InsightsAdaptersRegistrationTests
{
    [Fact]
    public void Every_provider_backed_insights_port_is_a_singleton_answered_here()
    {
        var services = new ServiceCollection();
        services.AddInsightsAdapters();

        AssertSingleton<IRepositoryDirectory, SettingsRepositoryDirectory>(services);
        AssertSingleton<IActivitySource, GitHubActivitySource>(services);
        AssertSingleton<IActivityBaselineSource, GitHubActivityBaselineSource>(services);
        AssertSingleton<ICopilotSpendSource, CopilotSpendSource>(services);
        AssertSingleton<IDriftIssueSource, GitHubDriftIssueSource>(services);
        AssertSingleton<IClaudeSpendSource, ClaudeSpendSource>(services);
        // The AI providers page's accounts (local ADR 0085 §5), answered by a factory over the
        // Claude settings file the host registers.
        AssertLifetime<IClaudeAccounts>(services, ServiceLifetime.Singleton);
        Assert.Equal(13, services.Count);
    }

    [Fact]
    public void The_joins_with_sessions_devbook_and_work_are_answered_here_too()
    {
        var services = new ServiceCollection();
        services.AddInsightsAdapters();

        AssertSingleton<IAssistantSessionSource, AgentSessionAssistantSessionSource>(services);
        AssertSingleton<IAssistantActivitySource, AgentActivityAssistantActivitySource>(services);
        AssertLifetime<IHoursWorkedSource>(services, ServiceLifetime.Singleton);
        AssertLifetime<IDriftUnitSource>(services, ServiceLifetime.Singleton);

        // Scoped: each reads a Work port that is scoped, and a singleton over it would be captive.
        AssertLifetime<ICompletedTaskSource>(services, ServiceLifetime.Scoped);
        AssertLifetime<IPlanProgressSource>(services, ServiceLifetime.Scoped);
    }

    [Fact]
    public void The_module_has_its_registration_entry_points_and_no_other()
    {
        // The provider adapters, and apart from them the usage read log in the workspace
        // folder (moved from FileSystem's workspace caches, local ADR 0085 §8); the adapters
        // folded into the module, so its own derivations and use cases register beside them.
        Assert.Equal(
            ["AddInsightsAdapters", "AddInsightsModule", "AddInsightsUseCases", "AddInsightsWorkspaceStores"],
            RegistrationEntryPoints(typeof(InsightsAdaptersRegistration).Assembly).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(typeof(GitHubSettingsStore))]
    [InlineData(typeof(ClaudeSettingsStore))]
    public void No_provider_project_registers_an_insights_adapter_any_more(Type providerType)
    {
        Assert.DoesNotContain(
            RegistrationEntryPoints(providerType.Assembly),
            name => name.Contains("Insights", StringComparison.Ordinal));
    }

    private static List<string> RegistrationEntryPoints(Assembly assembly) =>
        assembly.GetExportedTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetParameters() is [{ ParameterType: var first }, ..]
                && first == typeof(IServiceCollection))
            .Select(method => method.Name)
            .ToList();

    private static void AssertSingleton<TPort, TAdapter>(IServiceCollection services)
    {
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(TPort));
        Assert.Equal(typeof(TAdapter), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
    }

    private static void AssertLifetime<TPort>(IServiceCollection services, ServiceLifetime lifetime) =>
        Assert.Equal(lifetime, Assert.Single(services, d => d.ServiceType == typeof(TPort)).Lifetime);
}
