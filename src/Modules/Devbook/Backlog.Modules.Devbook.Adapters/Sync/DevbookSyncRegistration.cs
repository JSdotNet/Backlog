using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>Devbook's half of the annotation and devbook subject exchanges: what a head that
/// replicates them registers beside <c>AddAnnotationSyncClient</c> and
/// <c>AddDevbookSubjectSyncClient</c>.</summary>
public static class DevbookSyncRegistration
{
    /// <summary>
    /// Registers <see cref="AnnotationReplication"/> behind <see cref="IAnnotationReplication"/>.
    /// It needs the head's <c>IDevbookAnnotationStore</c> and
    /// <c>IDevbookAnnotationReplication</c>. Registers <see cref="DevbookSubjectReplication"/>
    /// behind <see cref="IDevbookSubjectReplication"/>; it needs the head's
    /// <c>IDevbookSubjectStateStore</c>. Transient, like the exchanges that ask for them.
    /// </summary>
    public static IServiceCollection AddDevbookSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IAnnotationReplication, AnnotationReplication>();
        services.TryAddTransient<IDevbookSubjectReplication, DevbookSubjectReplication>();

        return services;
    }
}
