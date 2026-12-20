using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Notifications.Adapters.Mcp;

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
        "NotificationCentre.Changed, over the repository every notification write goes through: the notification centre, the waiting badge, settings";

    /// <summary>
    /// The notification tools - <c>notify</c>, <c>ask</c>, <c>get_answer</c> and <c>close</c> -
    /// behind <c>notifications</c>, the key Notifications owns (local ADR 0039). Off, a desktop
    /// publishes nothing, so the tools that publish and poll are absent rather than present and
    /// refusing with <c>notifications.not_available</c>.
    /// </summary>
    public static McpToolGroup Notifications { get; } = new(
        NotificationsFeatures.Notifications,
        typeof(NotificationTools),
        [NotificationTools.Notify, NotificationTools.Ask, NotificationTools.GetAnswer, NotificationTools.Close]);

    /// <summary>
    /// <c>list_needs_you</c> and <c>answer_question</c>, the herdr mods' read of the questions
    /// waiting on the person and their answer to one (local ADR 0093 §11), behind
    /// <c>notifications</c> too: with notifications off there is nothing to read or answer.
    /// Each requires <c>herdr:mods</c>, a scope of its own, so no agent grant reaches them.
    /// </summary>
    public static McpToolGroup NeedsYou { get; } = new(
        NotificationsFeatures.Notifications,
        typeof(NeedsYouTools),
        [NeedsYouTools.ListNeedsYou, NeedsYouTools.AnswerQuestion]);

    /// <summary>
    /// <c>clear_notifications</c>, the person's request to settle the open notifications older than
    /// a cutoff, behind <c>notifications</c> too. It requires <c>work:admin</c>, the scope local ADR
    /// 0093 §11 gives any bulk change, so Windows Hello confirms every call (§17).
    /// </summary>
    public static McpToolGroup Clear { get; } = new(
        NotificationsFeatures.Notifications,
        typeof(ClearTools),
        [ClearTools.ClearNotifications]);

    /// <summary>The change sets and the restore proposal (local ADR 0086 §10), always listed.</summary>
    public static McpToolGroup Changes => ChangeTools.Group;

    /// <summary>Notifications' groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [ChangeTools.Group, Notifications, NeedsYou, Clear],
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
