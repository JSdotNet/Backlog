using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The ports a desktop head registers by forwarding to another project's
/// registration (local ADR 0085 §8 and §11), asserted the same way for the
/// MAUI head and the desktop harness.
/// </summary>
internal static class ForwardedPorts
{
    public static void AssertComposed(IServiceProvider services)
    {
        // Sync's port, answered in Repositories' adapters (which own the registry
        // and the accounts) and never in Sync's, which the phone composes too.
        var replication = services.GetService<IGitHubSettingsReplication>();
        Assert.NotNull(replication);
        Assert.Equal("Backlog.Modules.Repositories.Adapters", replication.GetType().Assembly.GetName().Name);
        Assert.Same(replication, services.GetRequiredService<IGitHubSettingsReplication>());

        // The task exchange's captures and notes go to the Inbox's answer, and the files
        // they name come through the Inbox's source over Sync's downloads (local ADR 0085 §11).
        Assert.Equal(
            "Backlog.Modules.Inbox.Adapters",
            services.GetRequiredService<INoteReplication>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Inbox.Adapters",
            services.GetRequiredService<IInboxAttachmentSource>().GetType().Assembly.GetName().Name);
        Assert.NotNull(services.GetRequiredService<ISyncAttachmentDownloads>());

        // The knowledge event exchange and the phone's attachment requests go to Events'
        // answer (local ADR 0085 §11).
        Assert.Equal(
            "Backlog.Modules.Events.Adapters",
            services.GetRequiredService<IEventReplication>().GetType().Assembly.GetName().Name);

        // Tasks and every Work document on the task feed go to Work's answer, and the
        // roadmap's first read waits for the loop's first pull through Work's catch-up over
        // Sync's trigger, which the loop answers (local ADR 0085 §11, decision Q6).
        Assert.Equal(
            "Backlog.Modules.Work.Adapters",
            services.GetRequiredService<ITaskReplication>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Work.Adapters",
            services.GetRequiredService<IRoadmapCatchUp>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Sync.Adapters",
            services.GetRequiredService<ITaskFeedTrigger>().GetType().Assembly.GetName().Name);

        // The session exchange lists and keeps through the Sessions answer, and the pane's
        // republish goes over Sync's trigger, which the loop answers (local ADR 0085 §11).
        Assert.Equal(
            "Backlog.Modules.Sessions.Adapters",
            services.GetRequiredService<ISessionReplication>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Sessions.Adapters",
            services.GetRequiredService<Backlog.Modules.Sessions.Abstractions.ISessionRecordPublisher>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Sync.Adapters",
            services.GetRequiredService<ISessionSyncTrigger>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Sync.Adapters",
            services.GetRequiredService<IThisDevice>().GetType().Assembly.GetName().Name);

        // The notification exchange writes, checks and closes through the Notifications answer,
        // which raises the pairing question too and reads the screenshots; the pairings it asks
        // about stay Sync's (local ADR 0085 §11).
        Assert.Equal(
            "Backlog.Modules.Notifications.Adapters",
            services.GetRequiredService<INotificationReplication>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Notifications.Adapters",
            services.GetRequiredService<IPairingNotices>().GetType().Assembly.GetName().Name);
        Assert.Equal(
            "Backlog.Modules.Sync.Adapters",
            services.GetRequiredService<IPairings>().GetType().Assembly.GetName().Name);

        // The Brain's watch and the Devbook panes share one refresher: the port is
        // the concrete registration, not a second instance beside it.
        Assert.Same(
            services.GetRequiredService<DevbookDatabaseRefresher>(),
            services.GetRequiredService<IDevbookDatabaseRefresher>());
    }
}
