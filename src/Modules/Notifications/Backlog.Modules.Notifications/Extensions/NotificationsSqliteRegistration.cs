using Backlog.Infrastructure.Sqlite;
using Microsoft.Extensions.DependencyInjection;

using Backlog.Modules.Notifications.Storage;

namespace Backlog.Modules.Notifications.Extensions;

/// <summary>Notifications' store in <c>backlog.db</c> (local ADR 0039 §3).</summary>
public static class NotificationsSqliteRegistration
{
    /// <summary>Where Notifications' table is set up among the others: after the
    /// Inbox's.</summary>
    public const int BootstrapOrder = 400;

    /// <summary>Registers the notifications this desktop owns, behind <see cref="INotificationRepository"/> and
    /// the read port <see cref="INotificationReads"/> — one row per notification,
    /// its accepted answer kept there until its handler takes it — rooted at
    /// <paramref name="rootDirectory"/>, and its table's bootstrap.</summary>
    public static IServiceCollection AddNotificationsSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap("notifications", BootstrapOrder, [SqliteNotificationRepository.Schema]));

        // One store behind both ports: the read port projects the rows the repository writes.
        services.AddSingleton(sp => new RootedSqliteNotificationRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<INotificationRepository>(sp => sp.GetRequiredService<RootedSqliteNotificationRepository>());
        services.AddSingleton<INotificationReads>(sp => sp.GetRequiredService<RootedSqliteNotificationRepository>());

        return services;
    }
}
