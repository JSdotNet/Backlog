using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.Mcp;

/// <summary>
/// The notification tools and the change sets an agent's restore is proposed from, with the
/// scope each tool requires and the notice each write raises. Notifications' inbound
/// surface, shipped from its adapters (local ADR 0085 §8); the channel composes it into the
/// catalog. The change tools ride here because a restore proposal is an ask: it publishes a
/// question and writes nothing else.
/// </summary>
public static class NotificationsMcpTools
{
    /// <summary>The notice a notification write raises.</summary>
    public const string NotificationChanges =
        "INotificationChangeNotice.Changed, raised once per notification by every command that stored one: the notification centre, the waiting badge, settings";

    /// <summary>Why the tools' commands begin no unit of work of their own.</summary>
    public const string ThroughTheUseCases =
        "As before the tool became a use case, its writes commit where the port they go through commits them: the notification use cases under the reply gate, the relay in its own.";

    /// <summary>
    /// The notification tools - <c>notify</c>, <c>ask</c>, <c>get_answer</c> and <c>close</c> -
    /// behind <c>notifications</c>, the key Notifications owns (local ADR 0039). Off, a desktop
    /// publishes nothing, so the tools that publish and poll are absent rather than present and
    /// refusing with <c>notifications.not_available</c>. One group per tool, each its use case's.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Notifications { get; } =
    [
        Group(typeof(NotifyPerson.Tool), NotifyPerson.Tool.Name),
        Group(typeof(AskPerson.Tool), AskPerson.Tool.Name),
        Group(typeof(GetAgentAnswer.Tool), GetAgentAnswer.Tool.Name),
        Group(typeof(CloseForAgent.Tool), CloseForAgent.Tool.Name),
    ];

    /// <summary>
    /// <c>list_needs_you</c> and <c>answer_question</c>, the herdr mods' read of the questions
    /// waiting on the person and their answer to one (local ADR 0093 §11), behind
    /// <c>notifications</c> too: with notifications off there is nothing to read or answer.
    /// Each requires <c>herdr:mods</c>, a scope of its own, so no agent grant reaches them.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> NeedsYou { get; } =
    [
        Group(typeof(ListNeedsYou.Tool), ListNeedsYou.Tool.Name),
        Group(typeof(AnswerQuestion.Tool), AnswerQuestion.Tool.Name),
    ];

    /// <summary>
    /// <c>clear_notifications</c>, the person's request to settle the open notifications older than
    /// a cutoff, behind <c>notifications</c> too. It requires <c>work:admin</c>, the scope local ADR
    /// 0093 §11 gives any bulk change, so Windows Hello confirms every call (§17).
    /// </summary>
    public static McpToolGroup Clear { get; } = Group(typeof(ClearNotifications.Tool), ClearNotifications.Tool.Name);

    /// <summary>The change sets and the restore proposal (local ADR 0086 §10), always listed: the
    /// journal is not switchable.</summary>
    public static IReadOnlyList<McpToolGroup> Changes { get; } =
    [
        new(FeatureKey: null, typeof(ListChangeSets.Tool), [ListChangeSets.Tool.Name]),
        new(FeatureKey: null, typeof(ProposeRestore.Tool), [ProposeRestore.Tool.Name]),
    ];

    /// <summary>Registers each tool's handler, which its <c>Tool</c> takes; called from the module's
    /// registration inside its <c>AddHandlers</c>.</summary>
    internal static void AddToolHandlers(IServiceCollection handlers)
    {
        handlers.AddTransient<ICommandHandler<NotifyPerson.Command, NotificationPublishedPayload>, NotifyPerson.Handler>();
        handlers.AddTransient<ICommandHandler<AskPerson.Command, NotificationPublishedPayload>, AskPerson.Handler>();
        handlers.AddTransient<ICommandHandler<GetAgentAnswer.Command, NotificationAnswerPayload>, GetAgentAnswer.Handler>();
        handlers.AddTransient<ICommandHandler<CloseForAgent.Command, NotificationAnswerPayload>, CloseForAgent.Handler>();
        handlers.AddTransient<IQueryHandler<ListNeedsYou.Query, NeedsYouListPayload>, ListNeedsYou.Handler>();
        handlers.AddTransient<ICommandHandler<AnswerQuestion.Command, NeedsYouAnswerPayload>, AnswerQuestion.Handler>();
        handlers.AddTransient<ICommandHandler<ClearNotifications.Command, ClearNotificationsPayload>, ClearNotifications.Handler>();
        handlers.AddTransient<IQueryHandler<ListChangeSets.Query, ChangeSetListPayload>, ListChangeSets.Handler>();
        handlers.AddTransient<ICommandHandler<ProposeRestore.Command, NotificationPublishedPayload>, ProposeRestore.Handler>();
    }

    private static McpToolGroup Group(Type tool, string name) => new(NotificationsFeatures.Notifications, tool, [name]);

    /// <summary>Notifications' groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [.. Changes, .. Notifications, .. NeedsYou, Clear],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ChangeTools.ListChangeSets] = McpScopes.WorkRead,
            [ChangeTools.ProposeRestore] = McpScopes.WorkWrite,

            [NotificationTools.Notify] = McpScopes.NotifyAsk,
            [NotificationTools.Ask] = McpScopes.NotifyAsk,
            [NotificationTools.GetAnswer] = McpScopes.NotifyAsk,
            [NotificationTools.Close] = McpScopes.NotifyAsk,

            [NeedsYouTools.ListNeedsYou] = McpScopes.HerdrMods,
            [NeedsYouTools.AnswerQuestion] = McpScopes.HerdrMods,

            [ClearTools.ClearNotifications] = McpScopes.WorkAdmin,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [NotificationTools.Notify] = NotificationChanges,
            [NotificationTools.Ask] = NotificationChanges,
            [NotificationTools.GetAnswer] = NotificationChanges,
            [NotificationTools.Close] = NotificationChanges,
            [NeedsYouTools.AnswerQuestion] = NotificationChanges,
            [ClearTools.ClearNotifications] = NotificationChanges,

            // A restore proposal is an ask: it publishes a question and writes nothing else.
            [ChangeTools.ProposeRestore] = NotificationChanges,
        })
    {
        // images on notify and ask needs runs:write (local ADR 0039 §8). Reporting a run already
        // lets a caller send evidence screenshots, so that scope gains no new reach, and the
        // Question hook's grant, which holds notify:ask alone, cannot attach.
        ArgumentScopes =
        [
            new(NotificationTools.Notify, NotificationTools.ImagesArgument, McpScopes.RunsWrite),
            new(NotificationTools.Ask, NotificationTools.ImagesArgument, McpScopes.RunsWrite),
        ],
    };
}
