using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The rules a ship watch is held to, one per invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#ship-watch</c> (local ADR 0079), each asked through
/// <see cref="Guard{T}.Check"/>.
/// </summary>
public static class ShipWatchRules
{
    /// <summary>Asked with the days a pinned configuration names.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-watch-lasts-at-most-seven-days</remarks>
    public static readonly Guard<int> AWatchLastsAtMostSevenDays = Rule.Guard<int>(
        "factory.ship-watch.a-watch-lasts-at-most-seven-days",
        days => days <= ShipLimits.MostDays,
        $"A watch lasts at most {ShipLimits.MostDays} days.");

    /// <summary>Asked with <see cref="ShipWatch.Handled"/> and the <c>event@head</c> about to be
    /// raised.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-the-same-failure-on-the-same-head-is-queued-once</remarks>
    public static readonly Guard<(IReadOnlySet<string> Handled, string Key)> TheSameFailureOnTheSameHeadIsQueuedOnce =
        Rule.Guard<(IReadOnlySet<string> Handled, string Key)>(
            "factory.ship-watch.the-same-failure-on-the-same-head-is-queued-once",
            raised => !raised.Handled.Contains(raised.Key),
            raised => $"{raised.Key} was handled already.");

    /// <summary>Asked with the head last cleared, null before any was, and the pull request's head
    /// now.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-push-is-cleared-again-before-it-may-merge</remarks>
    public static readonly Guard<(string? ClearedHead, string? Head)> APushIsClearedAgainBeforeItMerges =
        Rule.Guard<(string? ClearedHead, string? Head)>(
            "factory.ship-watch.a-push-is-cleared-again-before-it-merges",
            pull => ShipHeads.Same(pull.ClearedHead, pull.Head),
            pull => $"The head {pull.Head} is not cleared.");
}
