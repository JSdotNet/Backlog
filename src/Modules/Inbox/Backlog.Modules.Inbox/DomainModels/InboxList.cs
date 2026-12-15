using Backlog.Modules.Inbox.DomainModels.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Inbox.DomainModels;

/// <summary>
/// A list an item can be filed in — the organiser's leaf. Its own small root
/// rather than a child of the item: a list exists before anything is in it and
/// after everything has left, and deleting one is a handler write across every
/// item it held rather than a cascade the store could run on its own.
/// <para>
/// Local-only, and hard-deleted. Tombstoning exists for documents that travel
/// (local ADR 0005) and nothing replicates a list, so a deleted one leaves no
/// row behind.
/// </para>
/// </summary>
public sealed class InboxList : AggregateRoot<Guid>
{
    public static InboxList Create(string name, Guid? groupId, int order, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), name, groupId, order, createdAt: now);

    /// <summary>Full constructor, also used by storage to rehydrate a persisted
    /// list; storage calls <see cref="LoadStamps"/> last. The handler has already
    /// answered <c>inbox.list.needs_name</c> for a blank, so reaching here with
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
        if (refused is Error or Failure) return refused;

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
