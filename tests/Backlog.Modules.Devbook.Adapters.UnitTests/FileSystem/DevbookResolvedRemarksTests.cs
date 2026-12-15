using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem;

/// <summary>
/// Removing a chapter's resolved remarks at once — what the panels' "Remove
/// resolved" and <c>devbook_remove_resolved_notes</c> both do — over the real
/// store, so a removal is seen to leave the tombstone a deletion always leaves
/// (invariant <c>devbook.remark.deletion-leaves-tombstone</c>).
/// </summary>
public sealed class DevbookResolvedRemarksTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string Chapter = ".domain/devbook/features.md";

    private readonly TemporaryDirectory _temp = new("devbook-resolved-remarks-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private DevbookAnnotationStore Store() => new(_temp.Path, _time);

    /// <summary>A remark typed into, a minute after the last, so the store's
    /// oldest-first order is the order the test wrote them in.</summary>
    private DevbookAnnotation Written(DevbookAnnotationStore store, string body, bool resolved = false, string chapter = Chapter)
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        var remark = store.Add(Repository, chapter, 0, "DEV-TOWER");
        store.Edit(remark.Id, body);
        if (resolved) store.SetResolved(remark.Id, resolved: true);

        return store.Find(remark.Id)!;
    }

    [Fact]
    public void Only_the_resolved_remarks_are_removed_and_each_leaves_a_tombstone()
    {
        var store = Store();
        var open = Written(store, "Still open.");
        var done = Written(store, "Dealt with.", resolved: true);
        var alsoDone = Written(store, "Also dealt with.", resolved: true);
        _time.Advance(TimeSpan.FromMinutes(5));

        var removed = DevbookResolvedRemarks.Remove(store, store.List(Repository, Chapter));

        Assert.Equal([done.Id, alsoDone.Id], removed);
        Assert.Equal([open.Id], store.List(Repository, Chapter).Select(remark => remark.Id));

        Assert.All(
            [done.Id, alsoDone.Id],
            id =>
            {
                var tombstone = store.Find(id)!;
                Assert.Equal(_time.GetUtcNow(), tombstone.DeletedAt);
                Assert.Contains(tombstone, store.ListChangedSince(DateTimeOffset.MinValue));
            });

        // On disk, not only in memory.
        Assert.Equal([open.Id], new DevbookAnnotationStore(_temp.Path).List(Repository, Chapter).Select(remark => remark.Id));
    }

    /// <summary>A draft is never resolved and a tombstone is already gone: neither
    /// is touched, whatever flag it carries.</summary>
    [Fact]
    public void Drafts_and_tombstones_are_left_as_they_are()
    {
        var store = Store();
        var draft = store.Add(Repository, Chapter, 1, "DEV-TOWER");
        store.SetResolved(draft.Id, resolved: true);
        var gone = Written(store, "Gone already.", resolved: true);
        store.Delete(gone.Id);
        var tombstone = store.Find(gone.Id)!;
        _time.Advance(TimeSpan.FromMinutes(5));

        var removed = DevbookResolvedRemarks.Remove(store, [store.Find(draft.Id)!, tombstone]);

        Assert.Empty(removed);
        Assert.True(store.Find(draft.Id)!.IsDraft);
        Assert.Equal(tombstone, store.Find(gone.Id));
    }

    /// <summary>Only the remarks it is given: another chapter's resolved remark
    /// stays, and nothing resolved answers an empty list.</summary>
    [Fact]
    public void Only_the_remarks_given_are_considered()
    {
        var store = Store();
        var elsewhere = Written(store, "On another chapter.", resolved: true, chapter: ".domain/devbook/context.md");
        Written(store, "Open here.");

        Assert.Empty(DevbookResolvedRemarks.Remove(store, store.List(Repository, Chapter)));
        Assert.True(store.Find(elsewhere.Id)!.IsLive);
    }

    public void Dispose() => _temp.Dispose();
}
