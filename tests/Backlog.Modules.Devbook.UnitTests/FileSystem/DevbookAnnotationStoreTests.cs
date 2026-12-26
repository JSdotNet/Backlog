using System.Text.Json;

using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Contracts;

using Microsoft.Extensions.Time.Testing;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests.FileSystem;

/// <summary>
/// A person's remarks on Devbook chapters, on disk: one file per repository
/// under the storage folder, what survives a new store over the same folder,
/// what a push selects, and what a deletion leaves behind.
/// <para>
/// Real temp directories rather than a filesystem abstraction, for the reason
/// <see cref="WorkingHoursSettingsStoreTests"/> gives: the file is what is
/// under test.
/// </para>
/// </summary>
public class DevbookAnnotationStoreTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string Chapter = ".domain/devbook/features.md";

    private readonly TemporaryDirectory _temp = new("devbook-annotation-store-tests");

    private string _root => _temp.Path;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 9, 16, 9, 0, 0, TimeSpan.Zero));

    /// <summary>The same chapter, spelled the two ways a machine with
    /// <c>.arc42</c> pointed at <c>docs/arch</c> and a machine with the
    /// conventional folder each arrive at it by.</summary>
    private const string Decision = ".arc42/adr/0001-decision.md";

    private const string RelocatedDecision = "docs/arch/adr/0001-decision.md";

    /// <param name="folders">Where this machine has each devbook folder
    /// pointed. Omitted — which is what every test predating the canonical
    /// chapter key does — the store reads the conventional folders, and the
    /// remarks those tests file are already named by them.</param>
    private DevbookAnnotationStore Store(IDevbookFolderSource? folders = null) => new(_root, _time, folders);

    /// <summary>A machine with <c>.arc42</c> pointed somewhere other than the
    /// conventional folder. Only the folder list is answered; nothing in this
    /// store resolves a folder to a place on disk.</summary>
    private static IDevbookFolderSource Arc42At(string path) => Configured((".arc42", path));

    /// <summary>A machine with the named areas pointed somewhere other than their
    /// conventional folders.</summary>
    private static IDevbookFolderSource Configured(params (string Key, string Path)[] overrides) =>
        new StubFolderSource(
        [
            .. DevbookFolderSetting.Defaults().Select(folder =>
                overrides.FirstOrDefault(o => string.Equals(o.Key, folder.Key, StringComparison.OrdinalIgnoreCase)) is { Path: not null } match
                    ? folder with { Path = match.Path }
                    : folder)
        ]);

    [Fact]
    public void A_fresh_remark_is_a_draft_on_the_block_it_was_asked_for()
    {
        var store = Store();

        var remark = store.Add(Repository, Chapter, 2, "DEV-TOWER");

        var listed = Assert.Single(store.List(Repository, Chapter));
        Assert.Equal(remark.Id, listed.Id);
        Assert.Equal(2, listed.BlockIndex);
        Assert.True(listed.IsDraft);
        Assert.Equal("DEV-TOWER", listed.Author);
        Assert.Equal(_time.GetUtcNow(), listed.CreatedAt);
    }

    /// <summary>
    /// The replica keeps whichever copy carries the later stamp, and stamps
    /// come from each device's own clock. A remark that arrived from a machine
    /// whose clock runs ahead therefore carries a stamp this machine's clock
    /// has not reached yet — and an edit stamped "now" here would be older
    /// than the copy it edits, refused as stale, and lost in silence. So a
    /// local change always lands after the stamp it changes, clock or no clock.
    /// </summary>
    [Fact]
    public void An_edit_of_a_remark_that_arrived_from_a_faster_clock_still_lands_after_it()
    {
        var store = Store();
        var ahead = _time.GetUtcNow().AddSeconds(30);
        var theirs = new DevbookAnnotation(Guid.NewGuid(), Repository, Chapter, 2, "Theirs", "OTHER-PC", ahead, ahead);
        store.Apply(theirs);

        store.Edit(theirs.Id, "Mine, a moment later on a slower clock.");

        var edited = Assert.Single(store.List(Repository, Chapter));
        Assert.True(edited.UpdatedAt > ahead);
        Assert.Contains(store.ListChangedSince(ahead), remark => remark.Id == theirs.Id);
    }

    /// <inheritdoc cref="An_edit_of_a_remark_that_arrived_from_a_faster_clock_still_lands_after_it"/>
    [Fact]
    public void A_deletion_of_a_remark_that_arrived_from_a_faster_clock_still_lands_after_it()
    {
        var store = Store();
        var ahead = _time.GetUtcNow().AddSeconds(30);
        var theirs = new DevbookAnnotation(Guid.NewGuid(), Repository, Chapter, 2, "Theirs", "OTHER-PC", ahead, ahead);
        store.Apply(theirs);

        store.Delete(theirs.Id);

        var tombstone = Assert.Single(store.ListChangedSince(ahead));
        Assert.Equal(theirs.Id, tombstone.Id);
        Assert.NotNull(tombstone.DeletedAt);
        Assert.True(tombstone.UpdatedAt > ahead);
    }

    [Fact]
    public void A_remark_survives_a_new_store_over_the_same_folder()
    {
        var first = Store();
        var remark = first.Add(Repository, Chapter, 2, "DEV-TOWER");
        first.Edit(remark.Id, "Say which team owns this.");

        // A second store over the same root is what the app is after a restart,
        // and what the panel is after the Router remounted the pane and a new
        // panel asked the same singleton — either way, the file answers.
        var second = Store();

        var listed = Assert.Single(second.List(Repository, Chapter));
        Assert.Equal("Say which team owns this.", listed.Body);
    }

    [Fact]
    public void The_anchor_digest_survives_a_new_store_over_the_same_folder()
    {
        // The digest is only worth anything if it outlives the process that
        // took it: the chapter is edited between sessions, not during one.
        var first = Store();
        var remark = first.Add(Repository, Chapter, 2, "DEV-TOWER", "1f2e3d4c");
        first.Edit(remark.Id, "Say which team owns this.");

        var listed = Assert.Single(Store().List(Repository, Chapter));

        Assert.Equal("1f2e3d4c", listed.BlockHash);
        Assert.True(listed.IsAnchored);
    }

    [Fact]
    public void A_remark_made_without_a_digest_is_not_anchored()
    {
        // Every remark in every file written before this existed, and any block
        // with no text to digest. It has to keep working, unchanged.
        var store = Store();
        var remark = store.Add(Repository, Chapter, 2, "DEV-TOWER");

        Assert.Null(remark.BlockHash);
        Assert.False(remark.IsAnchored);
        Assert.Null(Assert.Single(Store().List(Repository, Chapter)).BlockHash);
    }

    [Fact]
    public void Each_repository_gets_its_own_file_under_the_storage_folder()
    {
        var store = Store();

        store.Add(Repository, Chapter, 0, "DEV-TOWER");
        store.Add("JSdotNet/Other", Chapter, 0, "DEV-TOWER");

        var folder = Path.Combine(_root, DevbookAnnotationStore.FolderName);
        var files = Directory.GetFiles(folder, "*.json");

        Assert.Equal(2, files.Length);
        Assert.Contains(files, file => Path.GetFileName(file).StartsWith("JSdotNet-Backlog-", StringComparison.Ordinal));
        Assert.Contains(files, file => Path.GetFileName(file).StartsWith("JSdotNet-Other-", StringComparison.Ordinal));

        // And each file names its repository, so a person opening one knows
        // whose remarks they are looking at.
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            Assert.False(string.IsNullOrEmpty(document.RootElement.GetProperty("repositoryAlias").GetString()));
        }
    }

    [Fact]
    public void Remarks_on_another_chapter_are_not_listed_for_this_one()
    {
        var store = Store();

        store.Add(Repository, Chapter, 0, "DEV-TOWER");
        store.Add(Repository, ".domain/devbook/domain.md", 0, "DEV-TOWER");

        Assert.Single(store.List(Repository, Chapter));
        Assert.Single(store.List(Repository, ".domain/devbook/domain.md"));
    }

    [Fact]
    public void An_unscoped_chapter_is_filed_under_the_empty_alias_every_time()
    {
        var store = Store();

        store.Add(null, Chapter, 0, "DEV-TOWER");

        Assert.Single(store.List(null, Chapter));
        Assert.Single(store.List(string.Empty, Chapter));
        Assert.Single(store.List("   ", Chapter));
    }

    [Fact]
    public void Editing_and_resolving_stamp_the_remark_for_the_next_push()
    {
        var store = Store();
        var remark = store.Add(Repository, Chapter, 0, "DEV-TOWER");
        var created = _time.GetUtcNow();

        _time.Advance(TimeSpan.FromMinutes(1));
        store.Edit(remark.Id, "Worth flagging before this ships.");

        _time.Advance(TimeSpan.FromMinutes(1));
        store.SetResolved(remark.Id, true);

        var stored = Assert.Single(store.List(Repository, Chapter));
        Assert.Equal("Worth flagging before this ships.", stored.Body);
        Assert.True(stored.Resolved);
        Assert.Equal(created, stored.CreatedAt);
        Assert.Equal(created.AddMinutes(2), stored.UpdatedAt);
    }

    [Fact]
    public void A_push_selects_what_changed_after_the_watermark_and_never_a_draft()
    {
        var store = Store();
        var draft = store.Add(Repository, Chapter, 0, "DEV-TOWER");

        _time.Advance(TimeSpan.FromMinutes(1));
        var written = store.Add(Repository, Chapter, 1, "DEV-TOWER");
        store.Edit(written.Id, "Written.");

        // The watermark a push leaves is the stamp of the last document it sent,
        // never the clock — and an edit in the same tick as its own creation is
        // stamped one tick past it, so the two are not the same instant here.
        var watermark = store.Find(written.Id)!.UpdatedAt;

        _time.Advance(TimeSpan.FromMinutes(1));
        var later = store.Add(Repository, Chapter, 2, "DEV-TOWER");
        store.Edit(later.Id, "Later.");

        var everything = store.ListChangedSince(DateTimeOffset.MinValue);
        Assert.DoesNotContain(everything, annotation => annotation.Id == draft.Id);
        Assert.Equal([written.Id, later.Id], everything.Select(annotation => annotation.Id));

        var since = store.ListChangedSince(watermark);
        Assert.Equal([later.Id], since.Select(annotation => annotation.Id));
    }

    [Fact]
    public void Deleting_a_draft_removes_it_outright()
    {
        var store = Store();
        var draft = store.Add(Repository, Chapter, 0, "DEV-TOWER");

        store.Delete(draft.Id);

        Assert.Empty(store.List(Repository, Chapter));
        Assert.Null(store.Find(draft.Id));
        Assert.Empty(store.ListChangedSince(DateTimeOffset.MinValue));
    }

    [Fact]
    public void Deleting_a_written_remark_leaves_a_tombstone_for_the_push()
    {
        var store = Store();
        var remark = store.Add(Repository, Chapter, 0, "DEV-TOWER");
        store.Edit(remark.Id, "Written.");

        _time.Advance(TimeSpan.FromMinutes(1));
        store.Delete(remark.Id);

        // Gone from the chapter, still in the store, and selected by a push.
        Assert.Empty(store.List(Repository, Chapter));

        var tombstone = Assert.Single(store.ListChangedSince(DateTimeOffset.MinValue));
        Assert.Equal(remark.Id, tombstone.Id);
        Assert.Equal(_time.GetUtcNow(), tombstone.DeletedAt);
        Assert.Equal(_time.GetUtcNow(), tombstone.UpdatedAt);

        // And it stays a tombstone: a second delete, an edit or a resolve
        // against it changes nothing.
        store.Delete(remark.Id);
        store.Edit(remark.Id, "Back again?");
        Assert.Equal("Written.", store.Find(remark.Id)!.Body);
    }

    [Fact]
    public void Applying_a_replicated_remark_writes_it_stamps_and_all()
    {
        var store = Store();
        var elsewhere = new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
        var replicated = new DevbookAnnotation(
            Guid.NewGuid(), Repository, Chapter, 3, "From the laptop.", "DEV-LAPTOP", elsewhere, elsewhere.AddMinutes(5));

        store.Apply(replicated);

        var listed = Assert.Single(store.List(Repository, Chapter));
        Assert.Equal(replicated, listed);

        // The stamps are the other device's, so a push after them does not
        // send the remark back where it came from.
        Assert.Empty(store.ListChangedSince(elsewhere.AddMinutes(5)));
    }

    [Fact]
    public void Every_write_says_so()
    {
        var store = Store();
        var raised = 0;
        store.Changed += () => raised++;

        var remark = store.Add(Repository, Chapter, 0, "DEV-TOWER");
        store.Edit(remark.Id, "Written.");
        store.SetResolved(remark.Id, true);
        store.Delete(remark.Id);

        Assert.Equal(4, raised);
    }

    [Fact]
    public void A_file_nobody_can_read_reads_as_empty_rather_than_failing()
    {
        var folder = Path.Combine(_root, DevbookAnnotationStore.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "broken.json"), "{ not json");

        var store = Store();

        Assert.Empty(store.List(Repository, Chapter));

        // And a write to a repository still lands in that repository's file.
        store.Add(Repository, Chapter, 0, "DEV-TOWER");
        Assert.Single(Store().List(Repository, Chapter));
    }

    [Fact]
    public void The_store_follows_the_root_it_is_pointed_at()
    {
        var other = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(other);
        var root = _root;
        var store = new DevbookAnnotationStore(() => root, _time);

        store.Add(Repository, Chapter, 0, "DEV-TOWER");
        Assert.Single(store.List(Repository, Chapter));

        // The backlog moved. The remarks in the old root stay there — a move
        // copies the owned folders, and that is WorkspaceSettingsStore's to do,
        // not this store's — and the store now reads the new place.
        root = other;
        Assert.Empty(store.List(Repository, Chapter));
        Assert.Equal(Path.Combine(other, DevbookAnnotationStore.FolderName), store.Directory);
    }

    [Fact]
    public void The_annotation_folder_is_one_a_move_carries()
    {
        Assert.Contains(DevbookAnnotationStore.FolderName, WorkspaceSettingsStore.OwnedRootFolders);
    }

    /// <summary>
    /// The defect this key exists to prevent. A remark written while this machine
    /// has <c>.arc42</c> pointed at <c>docs/arch</c> is filed under the
    /// conventional name, because that is the only name a second device — which
    /// may have the folder somewhere else again — can come looking with.
    /// </summary>
    [Fact]
    public void A_remark_on_a_relocated_folders_chapter_is_filed_under_the_conventional_name()
    {
        var store = Store(Arc42At("docs/arch"));

        var remark = store.Add(Repository, RelocatedDecision, 0, "DEV-TOWER");

        Assert.Equal(Decision, remark.ChapterPath);
        Assert.Single(store.List(Repository, Decision));
    }

    /// <summary>The question is canonicalized as well as the stored key, so the
    /// panel may go on asking in whatever spelling its area store hands it —
    /// which on this machine is the relocated one — and still be asking about the
    /// one chapter.</summary>
    [Fact]
    public void A_remark_is_found_by_either_spelling_of_the_chapter_it_is_on()
    {
        var store = Store(Arc42At("docs/arch"));

        store.Add(Repository, Decision, 0, "DEV-TOWER");

        Assert.Single(store.List(Repository, Decision));
        Assert.Single(store.List(Repository, RelocatedDecision));
    }

    /// <summary>
    /// What makes the key self-healing, and why nothing has to be pushed to fix a
    /// device that once wrote the old spelling: a remark arriving from another
    /// machine is filed under the name this one reads by, with every stamp
    /// exactly as it arrived. No stamp touched means nothing crosses the push
    /// watermark, so there is no storm and no refused re-offer.
    /// </summary>
    [Fact]
    public void A_remark_arriving_under_a_stale_spelling_is_filed_under_the_canonical_one()
    {
        var store = Store(Arc42At("docs/arch"));

        var elsewhere = new DateTimeOffset(2026, 9, 14, 8, 0, 0, TimeSpan.Zero);
        var replicated = new DevbookAnnotation(
            Guid.NewGuid(), Repository, "arch/adr/0001-decision.md", 3, "From the laptop.", "DEV-LAPTOP", elsewhere, elsewhere);

        store.Apply(replicated);

        var listed = Assert.Single(store.List(Repository, Decision));
        Assert.Equal(replicated.Id, listed.Id);
        Assert.Equal(Decision, listed.ChapterPath);
        Assert.Equal(elsewhere, listed.CreatedAt);
        Assert.Equal(elsewhere, listed.UpdatedAt);
        Assert.Empty(store.ListChangedSince(elsewhere));
    }

    /// <summary>
    /// Remarks already on disk under the old spelling. They take the canonical
    /// name when the store reads them, in memory and nowhere else: no stamp
    /// moves, so no row crosses the push watermark, and the file itself is left
    /// alone until an ordinary write rewrites it whole. A startup that rewrote
    /// every repository file would be exactly the destructive automatic
    /// migration guideline 0005 rules out, and it would buy nothing.
    /// </summary>
    [Fact]
    public void Remarks_already_on_disk_take_the_canonical_name_when_the_store_reads_them()
    {
        // Written by the store as it behaved before the key was pinned: the
        // relocated spelling, straight through.
        var before = Store();
        var written = before.Add(Repository, RelocatedDecision, 1, "DEV-TOWER");
        before.Edit(written.Id, "Why this one and not the other?");
        var stamped = before.Find(written.Id)!;
        Assert.Equal(RelocatedDecision, stamped.ChapterPath);

        var store = Store(Arc42At("docs/arch"));

        var listed = Assert.Single(store.List(Repository, Decision));
        Assert.Equal(written.Id, listed.Id);
        Assert.Equal("Why this one and not the other?", listed.Body);

        // Not one stamp moved, so nothing is offered to a push that was not
        // already being offered.
        Assert.Equal(stamped.CreatedAt, listed.CreatedAt);
        Assert.Equal(stamped.UpdatedAt, listed.UpdatedAt);
        Assert.Null(listed.DeletedAt);
        Assert.Empty(store.ListChangedSince(stamped.UpdatedAt));

        // And nothing was written back: reading is not a migration pass.
        var file = Assert.Single(Directory.EnumerateFiles(store.Directory, "*.json"));
        Assert.Contains(RelocatedDecision, File.ReadAllText(file), StringComparison.Ordinal);
    }

    /// <summary>
    /// The case canonicalizing creates: two remarks filed under two spellings of
    /// one chapter now answer to one name. They are separate remarks with
    /// separate ids and both have to survive — a key that merged or dropped one
    /// would be losing the person's writing to fix their addressing.
    /// </summary>
    [Fact]
    public void Two_remarks_filed_under_two_spellings_of_one_chapter_both_survive()
    {
        var before = Store();
        var relocated = before.Add(Repository, RelocatedDecision, 0, "DEV-TOWER");
        before.Edit(relocated.Id, "Written before the folder moved back.");
        var conventional = before.Add(Repository, Decision, 1, "DEV-LAPTOP");
        before.Edit(conventional.Id, "Written on the other machine.");

        var store = Store(Arc42At("docs/arch"));

        var listed = store.List(Repository, Decision);
        Assert.Equal(2, listed.Count);
        Assert.Contains(listed, annotation => annotation.Id == relocated.Id);
        Assert.Contains(listed, annotation => annotation.Id == conventional.Id);
    }

    /// <summary>
    /// A remark keyed with no folder segment — <c>adr/0001-decision.md</c> — is
    /// not migrated on load: no area claims the path, so the key it was filed
    /// under is the key it keeps, with every stamp as it was. It is not lost
    /// either, and it answers to that spelling alone. No build of the arc42
    /// panel files one (<c>DevbookChapterKeyTests</c> shows the catalog's paths
    /// always carry their folder), which is what makes asking under the
    /// canonical spelling alone safe.
    /// </summary>
    [Fact]
    public void A_remark_keyed_without_its_folder_keeps_that_key_when_the_store_reads_it()
    {
        const string Folderless = "adr/0001-decision.md";

        var before = Store();
        var written = before.Add(Repository, Folderless, 0, "DEV-TOWER");
        before.Edit(written.Id, "Filed without a folder.");
        var stamped = before.Find(written.Id)!;

        var store = Store(Arc42At("docs/arch"));

        Assert.Empty(store.List(Repository, Decision));

        var listed = Assert.Single(store.List(Repository, Folderless));
        Assert.Equal(written.Id, listed.Id);
        Assert.Equal(Folderless, listed.ChapterPath);
        Assert.Equal(stamped.CreatedAt, listed.CreatedAt);
        Assert.Equal(stamped.UpdatedAt, listed.UpdatedAt);
        Assert.Empty(store.ListChangedSince(stamped.UpdatedAt));
    }

    /// <summary>
    /// What <see cref="DevbookAnnotationStore.Add"/> hands back is what the store
    /// holds, under every configuration.
    /// <para>
    /// This is the one the first draft got wrong, and it is worth stating as a
    /// property rather than as a case. <c>Add</c> canonicalized the path and
    /// returned that, then the write canonicalized again — harmless for most
    /// layouts, but with <c>.arc42</c> at <c>docs/arch</c> and <c>.tech</c> at
    /// <c>.arc42/adr</c> the second pass moved the chapter on again, so the panel
    /// held <c>.arc42/adr/…</c> while the store held <c>.tech/…</c> and the
    /// remark vanished from the next refresh. One canonicalization, at one place,
    /// and the returned value read back out of storage rather than constructed
    /// beside it.
    /// </para>
    /// </summary>
    [Fact]
    public void What_add_hands_back_is_what_the_store_holds()
    {
        var store = Store(Configured((".arc42", "docs/arch"), (".tech", ".arc42/adr")));

        var remark = store.Add(Repository, RelocatedDecision, 0, "DEV-TOWER");

        Assert.Equal(Decision, remark.ChapterPath);
        Assert.Equal(remark.ChapterPath, store.Find(remark.Id)!.ChapterPath);

        var listed = Assert.Single(store.List(Repository, remark.ChapterPath));
        Assert.Equal(remark.Id, listed.Id);
        Assert.Equal(remark.ChapterPath, listed.ChapterPath);
    }

    /// <summary>The same property for the write replication makes: nothing is
    /// canonicalized on the way in and again on the way down.</summary>
    [Fact]
    public void An_applied_remark_is_canonicalized_once_under_a_nested_configuration()
    {
        var store = Store(Configured((".arc42", "docs/arch"), (".tech", ".arc42/adr")));

        var elsewhere = new DateTimeOffset(2026, 9, 14, 8, 0, 0, TimeSpan.Zero);
        var id = Guid.NewGuid();
        store.Apply(new DevbookAnnotation(
            id, Repository, RelocatedDecision, 0, "From the laptop.", "DEV-LAPTOP", elsewhere, elsewhere));

        Assert.Equal(Decision, store.Find(id)!.ChapterPath);
        Assert.Single(store.List(Repository, Decision));
    }

    /// <summary>A tombstone stays dead. Canonicalizing touches the address and
    /// nothing else, so a deleted remark is not re-offered to the reader by
    /// having been renamed.</summary>
    [Fact]
    public void A_deleted_remark_stays_deleted_under_its_canonical_name()
    {
        var before = Store();
        var remark = before.Add(Repository, RelocatedDecision, 0, "DEV-TOWER");
        before.Edit(remark.Id, "Struck out later.");
        before.Delete(remark.Id);
        var tombstone = before.Find(remark.Id)!;

        var store = Store(Arc42At("docs/arch"));

        Assert.Empty(store.List(Repository, Decision));
        Assert.Empty(store.List(Repository, RelocatedDecision));

        var found = store.Find(remark.Id);
        Assert.NotNull(found);
        Assert.Equal(Decision, found.ChapterPath);
        Assert.Equal(tombstone.DeletedAt, found.DeletedAt);
        Assert.Equal(tombstone.UpdatedAt, found.UpdatedAt);
        Assert.Empty(store.ListChangedSince(tombstone.UpdatedAt));
    }

    // ---- kind and branch (criterion 6) ------------------------------------------

    private const string FeatureBranch = "feature/remark-kinds";

    [Fact]
    public void A_remark_keeps_its_kind_and_branch_across_a_new_store()
    {
        var first = Store();
        var remark = first.Add(Repository, Chapter, 2, "DEV-TOWER", kind: DevbookAnnotationKind.Question, branch: FeatureBranch);
        first.Edit(remark.Id, "Who owns this?");

        var listed = Assert.Single(Store().List(Repository, Chapter, FeatureBranch));

        Assert.Equal(DevbookAnnotationKind.Question, listed.Kind);
        Assert.Equal(FeatureBranch, listed.Branch);
    }

    [Fact]
    public void A_file_written_before_kind_and_branch_reads_as_a_comment_on_the_default_branch()
    {
        var id = Guid.NewGuid();
        var folder = Path.Combine(_root, DevbookAnnotationStore.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "legacy.json"), $$"""
            {
              "repositoryAlias": "{{Repository}}",
              "annotations": [
                {
                  "id": "{{id}}",
                  "chapterPath": "{{Chapter}}",
                  "blockIndex": 2,
                  "body": "Written before kinds.",
                  "author": "DEV-TOWER",
                  "createdAt": "2026-09-01T09:00:00+00:00",
                  "updatedAt": "2026-09-01T09:00:00+00:00",
                  "resolved": false
                }
              ]
            }
            """);

        var listed = Assert.Single(Store().List(Repository, Chapter));

        Assert.Equal(id, listed.Id);
        Assert.Equal(DevbookAnnotationKind.Comment, listed.Kind);
        Assert.Null(listed.Branch);
    }

    [Fact]
    public void List_answers_only_the_remarks_for_the_branch_asked()
    {
        var store = Store();
        var onDefault = store.Add(Repository, Chapter, 0, "DEV-TOWER");
        var onFeature = store.Add(Repository, Chapter, 0, "DEV-TOWER", branch: FeatureBranch);

        Assert.Equal(onDefault.Id, Assert.Single(store.List(Repository, Chapter)).Id);
        Assert.Equal(onDefault.Id, Assert.Single(store.List(Repository, Chapter, branch: null)).Id);
        Assert.Equal(onFeature.Id, Assert.Single(store.List(Repository, Chapter, FeatureBranch)).Id);
        Assert.Empty(store.List(Repository, Chapter, "release/2026"));
    }

    [Fact]
    public void A_blank_branch_is_the_default_branch()
    {
        var store = Store();

        var remark = store.Add(Repository, Chapter, 0, "DEV-TOWER", branch: "   ");

        Assert.Null(remark.Branch);
        Assert.Single(store.List(Repository, Chapter));
    }

    // ---- quote --------------------------------------------------------------------

    [Fact]
    public void A_remark_keeps_the_passage_selected_across_a_new_store_an_edit_and_a_resolve()
    {
        var first = Store();
        var remark = first.Add(Repository, Chapter, 2, "DEV-TOWER", quote: "the hash says whether it is still there");
        first.Edit(remark.Id, "Which hash?");
        first.SetResolved(remark.Id, true);

        var listed = Assert.Single(Store().List(Repository, Chapter));

        Assert.Equal("the hash says whether it is still there", listed.Quote);
        Assert.Equal("Which hash?", listed.Body);
    }

    [Fact]
    public void The_passage_is_kept_as_one_line_whatever_the_view_sent()
    {
        var remark = Store().Add(Repository, Chapter, 2, "DEV-TOWER", quote: "  the index\n says   where ");

        Assert.Equal("the index says where", remark.Quote);
    }

    [Fact]
    public void A_remark_with_no_words_selected_has_no_quote()
    {
        var store = Store();
        store.Add(Repository, Chapter, 2, "DEV-TOWER", quote: " \t ");

        Assert.Null(Assert.Single(Store().List(Repository, Chapter)).Quote);
    }

    [Fact]
    public void A_file_written_before_the_quote_reads_as_no_quote()
    {
        var folder = Path.Combine(_root, DevbookAnnotationStore.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "legacy.json"), $$"""
            {
              "repositoryAlias": "{{Repository}}",
              "annotations": [
                {
                  "id": "{{Guid.NewGuid()}}",
                  "chapterPath": "{{Chapter}}",
                  "blockIndex": 2,
                  "body": "Written before quotes.",
                  "author": "DEV-TOWER",
                  "createdAt": "2026-09-01T09:00:00+00:00",
                  "updatedAt": "2026-09-01T09:00:00+00:00"
                }
              ]
            }
            """);

        Assert.Null(Assert.Single(Store().List(Repository, Chapter)).Quote);
    }

    [Fact]
    public void The_quote_is_written_to_the_file_as_quote()
    {
        Store().Add(Repository, Chapter, 2, "DEV-TOWER", quote: "kept words");

        var file = Assert.Single(Directory.GetFiles(Path.Combine(_root, DevbookAnnotationStore.FolderName), "*.json"));

        Assert.Contains("\"quote\": \"kept words\"", File.ReadAllText(file));
    }

    // ---- import (criteria 3 and 5) ----------------------------------------------

    private static DevbookAnnotation Imported(Guid id, string body = "An open note.", DateTimeOffset? at = null)
    {
        var authored = at ?? new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

        return new DevbookAnnotation(
            id, Repository, Chapter, 4, body, "Job", authored, authored,
            BlockHash: "1f2e3d4c", Kind: DevbookAnnotationKind.Flag);
    }

    [Fact]
    public void An_import_writes_a_remark_the_store_does_not_hold_with_its_authored_stamps()
    {
        var store = Store();
        var note = Imported(Guid.NewGuid());

        var written = store.ImportIfAbsent([note]);

        Assert.Equal(1, written);
        var listed = Assert.Single(Store().List(Repository, Chapter));
        Assert.Equal(note, listed);
    }

    [Fact]
    public void An_import_never_overwrites_a_remark_the_store_holds()
    {
        var store = Store();
        var id = Guid.NewGuid();
        store.Apply(Imported(id, "Edited by the person since.", _time.GetUtcNow()));

        var written = store.ImportIfAbsent([Imported(id)]);

        Assert.Equal(0, written);
        Assert.Equal("Edited by the person since.", store.Find(id)!.Body);
    }

    [Fact]
    public void An_import_never_brings_back_a_remark_the_person_deleted()
    {
        var store = Store();
        var id = Guid.NewGuid();
        store.Apply(Imported(id));
        store.Delete(id);

        var written = store.ImportIfAbsent([Imported(id)]);

        Assert.Equal(0, written);
        Assert.Empty(store.List(Repository, Chapter));
        Assert.NotNull(store.Find(id)!.DeletedAt);
    }

    [Fact]
    public void An_import_raises_changed_once_and_a_second_run_raises_none()
    {
        var store = Store();
        var notes = new[] { Imported(Guid.NewGuid()), Imported(Guid.NewGuid()) };
        var changes = 0;
        store.Changed += () => changes++;

        Assert.Equal(2, store.ImportIfAbsent(notes));
        Assert.Equal(1, changes);

        Assert.Equal(0, store.ImportIfAbsent(notes));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void An_imported_remark_stamped_in_the_past_is_not_pushed_as_a_new_change()
    {
        // Stamped with the authored time, so it sits behind the push watermark of
        // a device that has pushed since: each device imports for itself.
        var store = Store();

        store.ImportIfAbsent([Imported(Guid.NewGuid())]);

        Assert.Empty(store.ListChangedSince(_time.GetUtcNow().AddDays(-1)));
    }

    /// <summary>A remark in a root review folder named like a section's alias (local
    /// ADR 0089 §5) stays on that file: with the sections under <c>.devbook/</c>, the
    /// review folder's <c>design/brief.md</c> is not the section's
    /// <c>.devbook/design/brief.md</c>, in either direction.</summary>
    [Theory]
    [InlineData("design", "design/brief.md", ".devbook/design/brief.md")]
    [InlineData("arc42", "arc42/adr/0001-x.md", ".devbook/arc42/adr/0001-x.md")]
    public void A_remark_in_a_review_folder_named_like_an_alias_stays_on_its_file(string reviewFolder, string reviewPath, string sectionPath)
    {
        var store = Store(new StubFolderSource(DevbookFolderSetting.Defaults()) { ReviewFolderPaths = [reviewFolder] });

        store.Add(Repository, reviewPath, 0, "DEV-TOWER");
        store.Add(Repository, sectionPath, 1, "DEV-TOWER");

        Assert.Equal(reviewPath, Assert.Single(store.List(Repository, reviewPath)).ChapterPath);
        Assert.Equal(1, Assert.Single(store.List(Repository, sectionPath)).BlockIndex);
        Assert.Single(Store(new StubFolderSource(DevbookFolderSetting.Defaults()) { ReviewFolderPaths = [reviewFolder] }).List(Repository, reviewPath));
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>A remark written while the folder was <c>arc42</c> is on the same chapter once
    /// the repository has <c>architecture</c>, and one written after the move is filed beside it.</summary>
    [Fact]
    public void A_remark_outlives_the_rename()
    {
        const string before = ".devbook/arc42/adr/0001-decision.md";
        const string after = ".devbook/architecture/adr/0001-decision.md";
        var written = Store(new StubFolderSource(DevbookFolderSetting.Defaults())).Add(Repository, before, 0, "DEV-TOWER");

        var store = Store(new StubFolderSource(DevbookFolderSetting.Defaults()));
        var later = store.Add(Repository, after, 1, "DEV-TOWER");

        Assert.Equal(new HashSet<Guid> { written.Id, later.Id }, store.List(Repository, after).Select(remark => remark.Id).ToHashSet());
        Assert.Equal(2, store.List(Repository, before).Count);
        Assert.Equal(Decision, later.ChapterPath);
    }
}
