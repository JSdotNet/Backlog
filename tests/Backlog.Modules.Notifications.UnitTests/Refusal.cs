using Backlog.Modules.Notifications.Abstractions;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// How a test asserts a refusal a rule made (local ADR 0079 §3): coded with the rule's id inside
/// the context, and published by every edge under the code it always had.
/// </summary>
internal static class Refusal
{
    /// <summary>Asserts <paramref name="error"/> is coded <paramref name="rule"/> and published as
    /// <paramref name="published"/>.</summary>
    public static void Is(string rule, string published, Error error)
    {
        Assert.Equal(rule, error.Code);
        Assert.Equal(published, NotificationsPublishedCodes.For(error));
    }
}
