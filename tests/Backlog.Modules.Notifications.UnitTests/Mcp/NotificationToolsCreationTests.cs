using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Abstractions;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.UnitTests.Mcp;

/// <summary>
/// The notification tools as the SDK creates them, over the request's services, rather
/// than as a test constructs them.
/// </summary>
public sealed class NotificationToolsCreationTests
{
    /// <summary>
    /// The notification tools build the way the SDK builds them, with the question relay and
    /// its timings composed or not: a host without them keeps the Notifications-only tools.
    /// </summary>
    [Fact]
    public async Task The_notification_tools_build_with_or_without_the_question_relay()
    {
        var port = new FakeNotifications();
        var relay = new FakeQuestionRelay(TimeProvider.System);

        var bare = AskTool(new ServiceCollection()
            .AddSingleton<ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>>(port)
            .AddSingleton<IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>>>(port)
            .BuildServiceProvider());
        var relayed = AskTool(new ServiceCollection()
            .AddSingleton<ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>>(port)
            .AddSingleton<IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>>>(port)
            .AddSingleton<IQuestionRelay>(relay)
            .BuildServiceProvider());

        AskQuestion[] questions = [new("What should the module be called?")];
        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() =>
            bare.AskAsync(sessionId: "sess-1", questions: questions, cancellationToken: TestContext.Current.CancellationToken));
        var payload = await relayed.AskAsync(sessionId: "sess-1", questions: questions, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("session", payload.Route);
        Assert.Single(relay.Asked);
    }

    /// <summary>The <c>ask</c> tool as the host creates it: its handler built from what the host registered.</summary>
    private static AskPerson.Tool AskTool(IServiceProvider services) => new(ActivatorUtilities.CreateInstance<AskPerson.Handler>(services));
}
