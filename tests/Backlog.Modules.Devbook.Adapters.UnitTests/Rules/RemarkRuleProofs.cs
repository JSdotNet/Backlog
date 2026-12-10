using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.Sync;
using Backlog.Modules.Devbook.Remarks;
using JSdotNet.Domain.Testing;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per Remark rule in <c>DevbookAnnotationRules</c> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to
/// fail on an assertion for the rule to read PROVEN. The id is the invariant's <c>rule:</c> in
/// <c>.devbook/domain/devbook/domain.invariants.md</c>.
/// </summary>
public sealed class RemarkRuleProofs : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string Chapter = ".domain/devbook/features.md";
    private const string Host = "DEV-TOWER";

    private readonly TemporaryDirectory _temp = new("devbook-remark-rule-proofs");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private string Root => _temp.Path;

    private DevbookAnnotationStore Store() => new(Root, _time);

    private static DevbookAnnotation Remark(string body, DateTimeOffset stamped, DateTimeOffset? deletedAt = null) =>
        new(Guid.NewGuid(), Repository, Chapter, 2, body, "OTHER-PC", stamped, stamped, DeletedAt: deletedAt);

    [ProofFact("devbook.remark.change-stamps-later")]
    public void An_edit_of_a_remark_from_a_faster_clock_lands_after_it()
    {
        var store = Store();
        var ahead = _time.GetUtcNow().AddSeconds(30);
        var theirs = Remark("Theirs", ahead);
        store.Apply(theirs);

        store.Edit(theirs.Id, "Mine, a moment later on a slower clock.");

        Assert.True(store.Find(theirs.Id)!.UpdatedAt > ahead);
    }

    [ProofFact("devbook.remark.newer-version-wins")]
    public void An_older_copy_never_replaces_the_newer_one_held()
    {
        var store = Store();
        var held = Remark("Newer", _time.GetUtcNow());
        store.Apply(held);
        var older = held with { Body = "Older", UpdatedAt = held.UpdatedAt.AddMinutes(-5) };

        var taken = new DevbookAnnotationReplication(store).Offer(older);

        Assert.False(taken);
        Assert.Equal("Newer", store.Find(held.Id)!.Body);
    }

    [ProofFact("devbook.remark.deletion-leaves-tombstone")]
    public void Deleting_a_written_remark_leaves_a_tombstone()
    {
        var store = Store();
        var remark = store.Add(Repository, Chapter, 0, Host);
        store.Edit(remark.Id, "Say which team owns this.");

        store.Delete(remark.Id);

        var tombstone = store.Find(remark.Id);
        Assert.NotNull(tombstone);
        Assert.NotNull(tombstone.DeletedAt);
    }

    [ProofFact("devbook.remark.draft-stays-on-device")]
    public void A_draft_is_never_offered_to_a_push()
    {
        var store = Store();

        store.Add(Repository, Chapter, 0, Host);

        Assert.Empty(store.ListChangedSince(DateTimeOffset.MinValue));
    }

    [ProofFact("devbook.remark.deletion-carries-no-body")]
    public void A_tombstone_goes_out_without_the_body_or_the_quote()
    {
        var deleted = Remark(new string('x', 5000), _time.GetUtcNow(), deletedAt: _time.GetUtcNow()) with { Quote = "the passage" };

        var change = AnnotationReplicaDocuments.ToChange(deleted);

        Assert.Equal((string.Empty, (string?)null), (change.Annotation.Body, change.Annotation.Quote));
    }

    [ProofFact("devbook.remark.never-written-into-a-repository")]
    public void An_alias_that_climbs_out_still_files_the_remark_under_the_storage_folder()
    {
        var store = Store();

        store.Add("../outside", Chapter, 0, Host);

        // Asked of the root first: with the rule off the folder may not even exist.
        Assert.Empty(Directory.GetFiles(Root, "*.json"));
        Assert.Single(Directory.GetFiles(Path.Combine(Root, DevbookAnnotationStore.FolderName), "*.json"));
    }

    [ProofFact("devbook.remark.import-never-overwrites")]
    public void An_import_leaves_a_held_remark_as_it_is()
    {
        var store = Store();
        var held = Remark("Mine", _time.GetUtcNow());
        store.Apply(held);

        var written = store.ImportIfAbsent([held with { Body = "From the repository" }]);

        Assert.Equal(0, written);
        Assert.Equal("Mine", store.Find(held.Id)!.Body);
    }

    [ProofFact("devbook.remark.import-keeps-authored-time")]
    public void An_imported_remark_keeps_the_time_it_was_authored()
    {
        var store = Store();
        var authored = _time.GetUtcNow().AddDays(-2);
        var imported = Remark("From a review note", authored);

        store.ImportIfAbsent([imported]);

        Assert.Equal(authored, store.Find(imported.Id)!.UpdatedAt);
    }

    public void Dispose() => _temp.Dispose();
}
