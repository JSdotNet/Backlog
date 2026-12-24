using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// One proving test per rule in <see cref="InboxItemRules"/> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to
/// fail on an assertion for the rule to read PROVEN. The id is the invariant chapter's
/// <c>rule:</c> in <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class InboxItemRuleProofs
{
    private static readonly DateTimeOffset Noon = Items.Noon;

    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon.UtcDateTime);

    private static readonly string Digest = new('a', 64);

    private static InboxAttachment File(string name = "photo.jpg", Guid? id = null) =>
        InboxAttachment.Named(id ?? Guid.CreateVersion7(), name, "image/jpeg", 10, Digest).Expect("a file a fetch could honour");

    // --- Lifecycle -------------------------------------------------------------

    [ProofFact("inbox.item.status-lifecycle")]
    public void An_unprocessed_item_is_not_resurfaced()
    {
        var item = Items.Manual();

        var result = item.Resurface(Noon);

        Assert.True(result is Failure { Error: { Code: "inbox.item.status-lifecycle" } });
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
    }

    [ProofFact("inbox.item.routed-once")]
    public void A_routed_item_is_not_routed_again()
    {
        var item = Items.Manual();
        _ = item.RouteToBacklog([Guid.CreateVersion7()], [], Noon);
        var first = item.Routing;

        var result = item.RouteToBrain(Noon.AddMinutes(1));

        Assert.True(result is Failure { Error: { Code: "inbox.item.routed-once" } });
        Assert.Same(first, item.Routing);
    }

    [ProofFact("inbox.item.routed-item-never-archived")]
    public void A_routed_item_is_not_archived()
    {
        var item = Items.Manual();
        _ = item.RouteToBrain(Noon);

        var result = item.Archive(Noon.AddMinutes(1));

        Assert.True(result is Failure { Error: { Code: "inbox.item.routed-item-never-archived" } });
        Assert.Equal(InboxStatus.Triaged, item.Status);
    }

    [ProofFact("inbox.item.archived-item-never-routed")]
    public void An_archived_item_is_not_routed()
    {
        var item = Items.Manual();
        _ = item.Archive(Noon);

        var result = item.RouteToBrain(Noon.AddMinutes(1));

        Assert.True(result is Failure { Error: { Code: "inbox.item.archived-item-never-routed" } });
        Assert.Null(item.Routing);
    }

    [ProofFact("inbox.item.deferral-sets-review-date")]
    public void Deferring_a_deferred_item_moves_its_review_date()
    {
        var item = Items.Manual();
        _ = item.Defer(Today.AddDays(3), Noon);

        _ = item.Defer(Today.AddDays(7), Noon.AddMinutes(1));

        Assert.Equal(Today.AddDays(7), item.DeferredUntil);
    }

    [ProofFact("inbox.item.due-deferral-resurfaces")]
    public void A_deferral_whose_date_is_reached_comes_back_unprocessed()
    {
        var item = Items.Manual();
        _ = item.Defer(Today, Noon);

        var resurfaced = item.ResurfaceIfDue(Today, Noon.AddHours(1));

        Assert.True(resurfaced);
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
        Assert.Null(item.DeferredUntil);
    }

    [ProofFact("inbox.item.duplicate-names-what-it-duplicates")]
    public void An_item_archived_as_a_duplicate_names_the_task_it_repeats()
    {
        var item = Items.Manual();
        var task = Guid.CreateVersion7();

        _ = item.Archive(Noon, task, task: true);

        Assert.Equal(task, item.DuplicateOf);
        Assert.True(item.DuplicateOfTask);
    }

    [ProofFact("inbox.item.delete-keeps-owed-acknowledgement")]
    public void Deleting_an_open_phone_capture_still_owes_the_phone_its_acknowledgement()
    {
        var item = Items.FromPhone();

        _ = item.Delete(Noon);

        Assert.True(item.ReplicaAckPending);
    }

    // --- Taking a decision back ----------------------------------------------------

    [ProofFact("inbox.item.reopening-records-when")]
    public void Restoring_an_archived_item_records_when()
    {
        var item = Items.FromPhone();
        _ = item.Archive(Noon);
        var reopened = Noon.AddHours(1);

        _ = item.Restore(reopened);

        Assert.Equal(reopened, item.RestoredAt);
    }

    [ProofFact("inbox.item.reopened-item-outlasts-its-tombstone")]
    public void A_tombstone_stamped_before_the_restore_leaves_the_item_open()
    {
        var item = Items.FromPhone();
        _ = item.Archive(Noon);
        _ = item.Restore(Noon.AddHours(1));

        Assert.True(item.IsRestoredSince(Noon));
        Assert.False(item.IsRestoredSince(Noon.AddHours(2)));
    }

    // --- The phone's copy ---------------------------------------------------------

    [ProofFact("inbox.item.capture-edit-needs-an-open-replica")]
    public void An_archived_capture_takes_no_later_wording_from_the_phone()
    {
        var item = Items.FromPhone("Call the dentist");
        _ = item.Archive(Noon.AddHours(1));

        var result = item.ApplyCaptureEdit("Call the dentist on Monday", null, Noon.AddDays(1));

        Assert.True(result is Ok<bool> { Value: false });
        Assert.Equal("Call the dentist", item.Title);
    }

    // --- Reading the capture ------------------------------------------------------

    [ProofFact("inbox.item.unknown-kind-keeps-its-word")]
    public void A_kind_this_build_does_not_know_keeps_its_word()
    {
        var item = Items.Manual();

        _ = item.SetKind(ContentKind.Text, "podcast");

        Assert.Equal("podcast", item.KindSlug);
    }

    [ProofFact("inbox.item.person-is-never-a-tag")]
    public void A_person_among_the_tags_is_refused_and_the_tags_stay()
    {
        var item = Items.Manual();
        _ = item.SetTags([new InboxTag("sync", AutoGenerated: false)]);

        var result = item.SetTags([new InboxTag("#@bob", AutoGenerated: false)]);

        Assert.True(result is Failure { Error: { Code: "inbox.item.person-is-never-a-tag" } });
        Assert.Equal(["sync"], item.Tags.Select(tag => tag.Name));
    }

    [ProofFact("inbox.item.tags-are-bare-and-distinct")]
    public void Tags_are_stored_bare_and_once()
    {
        var item = Items.Manual();

        _ = item.SetTags([new InboxTag("#sync", AutoGenerated: false), new InboxTag("sync", AutoGenerated: false)]);

        Assert.Equal(["sync"], item.Tags.Select(tag => tag.Name));
    }

    [ProofFact("inbox.item.repositories-are-distinct")]
    public void Two_spellings_of_one_repository_are_one_assignment()
    {
        var item = Items.Manual();

        _ = item.SetRepoIds(["JSdotNet/Backlog", "jsdotnet/backlog"]);

        Assert.Equal(["JSdotNet/Backlog"], item.RepoIds);
    }

    [ProofFact("inbox.item.filing-is-not-triage")]
    public void An_archived_item_is_still_filed()
    {
        var item = Items.Manual();
        _ = item.Archive(Noon);
        var list = Guid.CreateVersion7();

        _ = item.MoveToList(list);

        Assert.Equal(list, item.ListId);
        Assert.Equal(InboxStatus.Archived, item.Status);
    }

    [ProofFact("inbox.item.suggestion-turned-down-once")]
    public void A_suggestion_turned_down_twice_is_recorded_once()
    {
        var item = Items.Manual();
        _ = item.DismissSuggestion("tag:sync");

        var again = item.DismissSuggestion("TAG:Sync ");

        Assert.False(again);
        Assert.Equal(["tag:sync"], item.DismissedSuggestions);
    }

    // --- Attachments -------------------------------------------------------------

    [ProofFact("inbox.item.file-held-once")]
    public void A_file_the_item_holds_is_not_recorded_again()
    {
        var item = Items.FromPhone();
        var file = File();
        _ = item.RecordAttachments([file]);

        var added = item.RecordAttachments([file]);

        Assert.Equal(0, added);
        Assert.Single(item.Attachments);
    }

    [ProofFact("inbox.item.recording-again-keeps-the-file")]
    public void A_replayed_capture_does_not_reset_a_downloaded_file()
    {
        var item = Items.FromPhone();
        var file = File();
        _ = item.RecordAttachments([file]);
        _ = item.MarkAttachmentDownloaded(file.Id, @"C:\inbox\photo.jpg", Noon);

        _ = item.RecordAttachments([File(id: file.Id)]);

        Assert.True(item.Attachments.Single().IsDownloaded);
    }

    [ProofFact("inbox.item.file-is-here-or-not")]
    public void A_download_after_a_failure_clears_the_failure()
    {
        var item = Items.FromPhone();
        var file = File();
        _ = item.RecordAttachments([file]);
        _ = item.MarkAttachmentFailed(file.Id, "offline", Noon);

        _ = item.MarkAttachmentDownloaded(file.Id, @"C:\inbox\photo.jpg", Noon.AddMinutes(1));

        var held = item.Attachments.Single();
        Assert.True(held.IsDownloaded);
        Assert.Null(held.LastError);
    }

    [ProofFact("inbox.item.file-name-is-unique-in-its-folder")]
    public void Two_files_with_one_name_are_kept_under_two_names()
    {
        var item = Items.FromPhone();
        var first = File();
        var second = File();
        _ = item.RecordAttachments([first, second]);

        Assert.Equal("photo.jpg", item.AttachmentFileName(first.Id));
        Assert.NotEqual("photo.jpg", item.AttachmentFileName(second.Id));
    }
}
