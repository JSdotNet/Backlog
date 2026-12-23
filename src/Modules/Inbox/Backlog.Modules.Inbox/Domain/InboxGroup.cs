using Backlog.Modules.Inbox.Contracts.Rules;
using Backlog.Modules.Inbox.Domain.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Inbox.Domain;

/// <summary>
/// A fold in the side menu that holds lists. Local-only and hard-deleted, for
/// the reasons <see cref="InboxList"/> gives; ungrouping is a handler that
/// moves the lists out and then removes the group, because no FK enforces the
/// relationship and none should — SQLite leaves FK enforcement off by default.
/// </summary>
public sealed class InboxGroup : AggregateRoot<Guid>
{
    public static InboxGroup Create(string name, int order, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), name, order, createdAt: now);

    /// <summary>Full constructor, also used by storage to rehydrate a persisted
    /// group; storage calls <see cref="LoadStamps"/> last.</summary>
    public InboxGroup(Guid id, string name, int order, DateTimeOffset createdAt)
        : base(id)
    {
        if (!InboxGroupRules.Named.Check(name)) throw new ArgumentException("A group needs a name.", nameof(name));

        Name = name.Trim();
        Order = order;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public string Name { get; private set; }

    public int Order { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Renames the group, trimmed; a blank name is refused
    /// (<see cref="InboxGroupRules.Named"/>).</summary>
    public Result Rename(string name)
    {
        var refused = InboxGroupRules.Named.Enforce(name);
        if (refused is Failure) return refused;

        Name = (name ?? string.Empty).Trim();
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
