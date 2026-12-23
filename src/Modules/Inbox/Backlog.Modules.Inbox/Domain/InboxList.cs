using Backlog.Modules.Inbox.Contracts.Rules;
using Backlog.Modules.Inbox.Domain.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Inbox.Domain;

/// <summary>
/// A list an item can be filed in — the organiser's leaf (.devbook/domain/inbox/domain.md#inbox-list).
/// Local-only and hard-deleted: nothing replicates a list, so a deleted one leaves no row behind.
/// </summary>
public sealed class InboxList : AggregateRoot<Guid>
{
    public static InboxList Create(string name, Guid? groupId, int order, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), name, groupId, order, createdAt: now);

    /// <summary>Full constructor, also used by storage to rehydrate a persisted
    /// list; storage calls <see cref="LoadStamps"/> last. The handler has already
    /// answered <c>inbox.list.named</c> for a blank, so reaching here with
    /// one is a bug rather than input.</summary>
    public InboxList(Guid id, string name, Guid? groupId, int order, DateTimeOffset createdAt)
        : base(id)
    {
        if (!InboxListRules.Named.Check(name)) throw new ArgumentException("A list needs a name.", nameof(name));

        Name = name.Trim();
        GroupId = groupId;
        Order = order;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public string Name { get; private set; }

    /// <summary>The group this list sits in, or null at the top level.</summary>
    public Guid? GroupId { get; private set; }

    public int Order { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Renames the list, trimmed; a blank name is refused
    /// (<see cref="InboxListRules.Named"/>).</summary>
    public Result Rename(string name)
    {
        var refused = InboxListRules.Named.Enforce(name);
        if (refused is Failure) return refused;

        Name = (name ?? string.Empty).Trim();
        Touch();
        return Result.Success();
    }

    public Result MoveToGroup(Guid? groupId)
    {
        GroupId = groupId;
        Touch();
        return Result.Success();
    }

    public Result SetOrder(int order)
    {
        Order = order;
        Touch();
        return Result.Success();
    }

    public Result LoadStamps(DateTimeOffset updatedAt)
    {
        UpdatedAt = updatedAt;
        return Result.Success();
    }

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}
