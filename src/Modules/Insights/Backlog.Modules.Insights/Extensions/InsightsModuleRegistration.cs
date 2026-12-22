using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Extensions;

/// <summary>
/// The module's composition root. A host calls this once and gets both halves of
/// the Insights view - the derivations and the use cases the parts send over them; it
/// never registers a derivation itself.
/// </summary>
/// <remarks>
/// The ports are left to the host (<c>AddInsightsAdapters()</c>, <c>AddInsightsUi()</c>, or a
/// test's fake). Services are scoped, so closing the view drops what it fetched.
/// <see cref="TimeProvider"/> is added only if the host has none.
/// </remarks>
public static class InsightsModuleRegistration
{
    public static IServiceCollection AddInsightsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IProductivityInsights, ProductivityInsights>();
        services.AddScoped<ISessionInsights, SessionInsights>();
        services.AddScoped<ICostInsights, CostInsights>();
        services.AddScoped<ITaskInsights, TaskInsights>();
        services.AddScoped<IHoursWorkedInsights, HoursWorkedInsights>();
        services.AddScoped<IDriftInsights, DriftInsights>();
        services.AddScoped<IAttentionInsights, AttentionInsights>();

        services.TryAddTimeProvider();

        // The reads and refreshes the parts send, each a handler over the derivations above.
        return services.AddInsightsUseCases();
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(TimeProvider))) return;

        services.AddSingleton(TimeProvider.System);
    }
}
