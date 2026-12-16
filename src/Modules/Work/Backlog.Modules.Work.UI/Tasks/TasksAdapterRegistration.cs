using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// Wires the adapters that answer Work's workspace-facing task ports.
/// </summary>
/// <remarks>
/// Separate from <c>AddTasksModule()</c> so the host picks the providers and a test
/// replaces this call. Call it after registering <c>GitHubSettingsStore</c>, which the
/// adapter holds but does not construct.
/// </remarks>
public static class TasksAdapterRegistration
{
    public static IServiceCollection AddTasksAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IRepositoryDirectory, SettingsRepositoryDirectory>();

        // The installed connectors and the connected targets, as the Tasks screens
        // draw them. A singleton because who "me" is at a source is asked once per
        // session, not once per window.
        services.TryAddSingleton<LinkedTaskSources>();

        return services;
    }
}
