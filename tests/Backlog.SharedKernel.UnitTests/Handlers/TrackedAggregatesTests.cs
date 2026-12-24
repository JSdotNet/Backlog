using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;

namespace Backlog.SharedKernel.UnitTests.Handlers;

/// <summary>
/// The set a command tracks its aggregates into (local ADR 0086 §6). A later version of an immutable
/// aggregate carries the events of the version it was built from, so tracking both hands each event
/// on once.
/// </summary>
public sealed class TrackedAggregatesTests
{
    public sealed record Noted(Guid Id) : IDomainEvent;

    /// <summary>An immutable aggregate whose one behaviour answers a new version raising <see cref="Noted"/>.</summary>
    public sealed record Note : ImmutableAggregateRoot<Note, Guid>
    {
        private Note(Guid id) => Id = id;

        public override Guid Id { get; }

        public static Note New() => new(Guid.NewGuid());

        public Note Touched() => Raise(new Noted(Id));

        public bool Equals(Note? other) => base.Equals(other);

        public override int GetHashCode() => base.GetHashCode();
    }

    [Fact]
    public void Two_tracked_versions_of_one_immutable_aggregate_hand_their_shared_event_on_once()
    {
        var tracked = new TrackedAggregates();
        var first = Note.New().Touched();
        var second = first.Touched();

        tracked.Add(first, "note", first.Id.ToString());
        tracked.Add(second, "note", second.Id.ToString());
        var events = tracked.DequeueEvents();

        Assert.Equal(2, second.PendingEvents.Length);
        Assert.Equal(second.PendingEvents.ToArray(), events.ToArray());
        Assert.Empty(tracked.DequeueEvents());
        Assert.Single(tracked);
    }

    [Fact]
    public void Two_equal_events_raised_by_two_versions_are_each_handed_on()
    {
        var tracked = new TrackedAggregates();
        var note = Note.New();
        var one = note.Touched();
        var other = note.Touched();

        tracked.Add(one, "note", note.Id.ToString());
        tracked.Add(other, "note", note.Id.ToString());

        Assert.Equal(2, tracked.DequeueEvents().Count);
    }
}
