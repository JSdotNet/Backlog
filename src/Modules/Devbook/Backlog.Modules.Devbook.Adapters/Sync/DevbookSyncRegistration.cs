using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>Devbook's half of the annotation exchange: what a head that replicates remarks
/// registers beside <c>AddAnnotationSyncClient</c>.</summary>
public static class DevbookSyncRegistration
{
    /// <summary>
    /// Registers <see cref="AnnotationReplication"/> behind <see cref="IAnnotationReplication"/>.
    /// It needs the head's <c>IDevbookAnnotationStore</c> and
    /// <c>IDevbookAnnotationReplication</c>. Transient, like the exchange that asks for it.
    /// </summary>
    public static IServiceCollection AddDevbookSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IAnnotationReplication, AnnotationReplication>();

        return services;
    }
}
