using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.AdviseTriage;
using Backlog.Modules.Inbox.Features.ProposeTriagePass;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// The AI triage of local ADR 0023, as the module asks it: only of an advisor
/// that can run, with exactly the context §1 allows — the open tasks, the
/// other unprocessed items, the configured repositories and the lists — and
/// with the answer held to that context, so nothing the reader is shown names
/// what they cannot find.
/// </summary>
public sealed class TriageAdvisorTests
{
    private static readonly string[] Repositories = ["acme/web", "acme/api"];

    // --- The cards ----------------------------------------------------------------

    [Fact]
    public async Task Without_an_advisor_the_cards_are_not_configured()
    {
        var (store, item, _) = Inbox();

        var result = await Advise(store, advisor: null, item.Id);

        Assert.Equal("inbox.triage.not_configured", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public async Task An_advisor_that_cannot_run_is_not_asked()
    {
        var (store, item, _) = Inbox();
        var advisor = new FakeTriageAdvisor { IsAvailable = false };

        var result = await Advise(store, advisor, item.Id);

        Assert.Equal("inbox.triage.not_configured", Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Empty(advisor.AdviceRequests);
    }

    [Fact]
    public async Task An_unknown_item_is_not_found_and_a_decided_one_is_refused()
    {
        var (store, _, _) = Inbox();
        var decided = Items.Manual("Already archived");
        decided.Archive(Items.Noon);
        store.Seed(decided);
        var advisor = new FakeTriageAdvisor();

        Assert.Equal(InboxErrors.ItemNotFound.Code, Assert.IsType<Failure>((await Advise(store, advisor, Guid.NewGuid())).Value).Error.Code);
        Assert.Equal(InboxErrors.ItemAlreadyDecided.Code, Assert.IsType<Failure>((await Advise(store, advisor, decided.Id)).Value).Error.Code);
        Assert.Empty(advisor.AdviceRequests);
    }

    [Fact]
    public async Task The_context_carries_the_open_tasks_the_other_unprocessed_items_the_repositories_and_the_lists()
    {
        var (store, item, other) = Inbox();
        var deferred = Items.Manual("Deferred one");
        deferred.Defer(null, Items.Noon);
        store.Seed(deferred);
        var list = InboxList.Create("Reading", null, 0, Items.Noon);
        store.Seed(list);
        var open = Task("Fix the login page", isOpen: true, status: "ready");
        var done = Task("Ship the old thing", isOpen: false, status: "done");
        var advisor = new FakeTriageAdvisor();

        await Advise(store, advisor, item.Id, new FakeTaskReferences(open, done));

        var (asked, context) = Assert.Single(advisor.AdviceRequests);
        Assert.Equal(item.Id, asked.Id);
        Assert.Equal(item.Title, asked.Title);
        var task = Assert.Single(context.OpenTasks);
        Assert.Equal((open.Id, "Fix the login page", "ready"), (task.Id, task.Title, task.Status));
        Assert.Equal([other.Id], context.OtherItems.Select(o => o.Id));
        Assert.Equal(Repositories, context.Repositories);
        Assert.Equal((list.Id, "Reading"), (Assert.Single(context.Lists).Id, context.Lists[0].Name));
    }

    [Fact]
    public async Task An_item_with_a_photo()
    {
        // Given a note with a downloaded photo, an archived item, and one open and one closed task
        var store = new InMemoryInboxStore();
        var item = InboxItem.Capture(
            "Whiteboard after standup",
            new InboxSource("mobile", Person: null),
            sourceUrl: null,
            ContentKind.Note,
            capturedAt: Items.Noon,
            receivedAt: Items.Noon,
            replicaBacked: false);
        item.EditNote("Whiteboard after standup", "Ask Dana about the retry budget.", Items.Noon);
        var photo = InboxAttachment.Named(Guid.CreateVersion7(), "IMG_0042.jpg", "image/jpeg", 3, new string('a', 64));
        item.RecordAttachments([photo]);
        item.MarkAttachmentDownloaded(photo.Id, "attachments/IMG_0042.jpg", Items.Noon);
        var archived = Items.Manual("Archived capture");
        archived.Archive(Items.Noon);
        store.Seed(item);
        store.Seed(archived);
        var open = Task("Fix the login page", isOpen: true, status: "ready");
        var closed = Task("Ship the old thing", isOpen: false, status: "done");
        var advisor = new FakeTriageAdvisor();

        // When the advisor is asked about the note
        await Advise(store, advisor, item.Id, new FakeTaskReferences(open, closed));

        // Then it gets the note's text and the open task, and nothing names the photo or the archived item
        var (sent, context) = Assert.Single(advisor.AdviceRequests);
        Assert.Equal("Ask Dana about the retry budget.", sent.BodyMd);
        // The DTO has no attachment field, so a photo can only leak through the
        // fields that do leave: none of them names the file or where it lies.
        Assert.DoesNotContain(
            new[] { sent.Title, sent.BodyMd, sent.SourceUrl ?? string.Empty }.Concat(sent.Tags),
            field => field.Contains("IMG_0042", StringComparison.OrdinalIgnoreCase));
        Assert.Equal([open.Id], context.OpenTasks.Select(task => task.Id));
        Assert.DoesNotContain(context.OtherItems, other => other.Id == archived.Id);
    }

    [Fact]
    public async Task A_duplicate_of_an_open_task_comes_back_under_the_tasks_own_title()
    {
        var (store, item, _) = Inbox();
        var open = Task("Fix the login page", isOpen: true);
        var advisor = new FakeTriageAdvisor
        {
            Advice = new InboxTriageAdviceDto(
                Guid.Empty,
                new InboxTriageDuplicateDto(InboxTriageTargetKind.Task, open.Id, "whatever the model said", "Same fix."),
                null,
                ["ACME/web", "evil/repo"]),
        };

        var advice = Assert.IsType<Ok<InboxTriageAdviceDto>>((await Advise(store, advisor, item.Id, new FakeTaskReferences(open))).Value).Value;

        Assert.Equal(item.Id, advice.ItemId);
        Assert.Equal("Fix the login page", advice.Duplicate?.TargetTitle);
        Assert.Equal(["acme/web"], advice.Repositories);
    }

    [Fact]
    public async Task A_duplicate_naming_the_item_itself_or_something_unknown_is_dropped()
    {
        var (store, item, _) = Inbox();

        foreach (var (kind, id) in new[]
        {
            (InboxTriageTargetKind.InboxItem, item.Id),
            (InboxTriageTargetKind.Task, Guid.NewGuid()),
            (InboxTriageTargetKind.InboxItem, Guid.NewGuid()),
        })
        {
            var advisor = new FakeTriageAdvisor
            {
                Advice = new InboxTriageAdviceDto(Guid.Empty, new InboxTriageDuplicateDto(kind, id, "x", "y"), null, []),
            };

            var advice = Assert.IsType<Ok<InboxTriageAdviceDto>>((await Advise(store, advisor, item.Id)).Value).Value;

            Assert.Null(advice.Duplicate);
        }
    }

    [Fact]
    public async Task A_plan_keeps_the_known_members_with_the_item_first_and_needs_two()
    {
        var (store, item, other) = Inbox();
        var advisor = new FakeTriageAdvisor
        {
            Advice = new InboxTriageAdviceDto(Guid.Empty, null, new InboxTriagePlanGroupingDto("Login work", [other.Id, Guid.NewGuid()], "Both are login."), []),
        };

        var advice = Assert.IsType<Ok<InboxTriageAdviceDto>>((await Advise(store, advisor, item.Id)).Value).Value;

        Assert.Equal([item.Id, other.Id], advice.Plan?.ItemIds);

        advisor.Advice = new InboxTriageAdviceDto(Guid.Empty, null, new InboxTriagePlanGroupingDto("Alone", [Guid.NewGuid()], "No."), []);
        Assert.Null(Assert.IsType<Ok<InboxTriageAdviceDto>>((await Advise(store, advisor, item.Id)).Value).Value.Plan);
    }

    [Fact]
    public async Task A_failed_advisor_answer_is_passed_through()
    {
        var (store, item, _) = Inbox();
        var advisor = new FakeTriageAdvisor { FailWith = InboxErrors.TriageFailed("Azure Foundry returned 503: busy") };

        var result = await Advise(store, advisor, item.Id);

        Assert.Equal("inbox.triage.failed", Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Equal("Azure Foundry returned 503: busy", Assert.IsType<Failure>(result.Value).Error.Message);
    }

    // --- The pass -----------------------------------------------------------------

    [Fact]
    public async Task Without_an_advisor_the_pass_is_not_configured()
    {
        var (store, item, _) = Inbox();

        var result = await Pass(store, advisor: null, [item.Id]);

        Assert.Equal("inbox.triage.not_configured", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public async Task The_pass_asks_about_the_unprocessed_items_only_and_compares_with_the_rest()
    {
        var (store, item, other) = Inbox();
        var third = Items.Manual("Third capture");
        store.Seed(third);
        var decided = Items.Manual("Decided");
        decided.Archive(Items.Noon);
        store.Seed(decided);
        var advisor = new FakeTriageAdvisor();

        await Pass(store, advisor, [item.Id, decided.Id, Guid.NewGuid(), other.Id]);

        var (items, context) = Assert.Single(advisor.PassRequests);
        Assert.Equal([item.Id, other.Id], items.Select(i => i.Id));
        Assert.Equal([third.Id], context.OtherItems.Select(o => o.Id));
    }

    [Fact]
    public async Task A_slice_with_nothing_unprocessed_is_an_empty_pass_without_a_call()
    {
        var (store, _, _) = Inbox();
        var decided = Items.Manual("Decided");
        decided.Archive(Items.Noon);
        store.Seed(decided);
        var advisor = new FakeTriageAdvisor();

        var result = await Pass(store, advisor, [decided.Id]);

        Assert.Same(InboxTriagePassDto.Nothing, Assert.IsType<Ok<InboxTriagePassDto>>(result.Value).Value);
        Assert.Empty(advisor.PassRequests);
    }

    [Fact]
    public async Task The_pass_is_held_to_its_items_and_places_each_item_once()
    {
        var (store, item, other) = Inbox();
        var third = Items.Manual("Third capture");
        var fourth = Items.Manual("Fourth capture");
        var fifth = Items.Manual("Fifth capture");
        store.Seed(third);
        store.Seed(fourth);
        store.Seed(fifth);
        var list = InboxList.Create("Reading", null, 0, Items.Noon);
        store.Seed(list);
        var open = Task("Fix the login page", isOpen: true);
        var stranger = Guid.NewGuid();
        var advisor = new FakeTriageAdvisor
        {
            Pass = new InboxTriagePassDto(
                Plans:
                [
                    new("Login", [item.Id, other.Id, stranger], ["acme/web", "evil/repo"], "Both login.", 1.7),
                    new("Too small", [third.Id], [], "One item.", 0.9),
                ],
                Duplicates:
                [
                    new(item.Id, InboxTriageTargetKind.Task, open.Id, InboxDuplicateAction.MergeIntoTask, "Already planned.", 0.9),
                    new(third.Id, InboxTriageTargetKind.InboxItem, fourth.Id, InboxDuplicateAction.MergeIntoTask, "Not a task.", 0.9),
                    new(third.Id, InboxTriageTargetKind.Task, open.Id, InboxDuplicateAction.MergeIntoTask, "Same.", 0.8),
                ],
                Routes:
                [
                    new(fourth.Id, "Prompt", ["acme/api"], "Code.", 0.5),
                    new(fifth.Id, "epic", [], "Unknown type.", 0.9),
                ],
                Filings: [new(fifth.Id, Guid.NewGuid(), "No such list.", 0.9)],
                Archives: [new(stranger, "Not in the pass.", 0.9)],
                Unplaced: []),
        };

        var pass = Assert.IsType<Ok<InboxTriagePassDto>>((await Pass(store, advisor, [item.Id, other.Id, third.Id, fourth.Id, fifth.Id], new FakeTaskReferences(open))).Value).Value;

        var plan = Assert.Single(pass.Plans);
        Assert.Equal([item.Id, other.Id], plan.ItemIds);
        Assert.Equal(["acme/web"], plan.Repositories);
        Assert.Equal(1, plan.Confidence);

        Assert.Equal(third.Id, Assert.Single(pass.Duplicates).ItemId);

        var route = Assert.Single(pass.Routes);
        Assert.Equal((fourth.Id, "prompt"), (route.ItemId, route.EntryType));

        Assert.Empty(pass.Filings);
        Assert.Empty(pass.Archives);
        Assert.Equal([fifth.Id], pass.Unplaced);
    }

    [Fact]
    public async Task A_pair_whose_other_half_is_already_in_a_plan_is_dropped()
    {
        var (store, item, other) = Inbox();
        var third = Items.Manual("Third capture");
        store.Seed(third);
        var advisor = new FakeTriageAdvisor
        {
            Pass = InboxTriagePassDto.Nothing with
            {
                Plans = [new("Login", [item.Id, other.Id], [], "Both login.", 0.9)],
                Duplicates = [new(third.Id, InboxTriageTargetKind.InboxItem, item.Id, InboxDuplicateAction.KeepOneAttachOther, "Same.", 0.9)],
            },
        };

        var pass = Assert.IsType<Ok<InboxTriagePassDto>>((await Pass(store, advisor, [item.Id, other.Id, third.Id])).Value).Value;

        Assert.Single(pass.Plans);
        Assert.Empty(pass.Duplicates);
        Assert.Equal([third.Id], pass.Unplaced);
    }

    [Fact]
    public async Task A_kept_pair_carries_its_targets_title_and_a_tasks_status_from_the_context()
    {
        var (store, item, other) = Inbox();
        var third = Items.Manual("Login button misaligned again");
        store.Seed(third);
        var open = Task("Fix the login page", isOpen: true, status: "in progress");
        var advisor = new FakeTriageAdvisor
        {
            Pass = InboxTriagePassDto.Nothing with
            {
                Duplicates =
                [
                    new(item.Id, InboxTriageTargetKind.Task, open.Id, InboxDuplicateAction.MergeIntoTask, "Same fix.", 0.9),
                    new(third.Id, InboxTriageTargetKind.InboxItem, other.Id, InboxDuplicateAction.KeepOneAttachOther, "Same.", 0.9),
                ],
            },
        };

        var pass = Assert.IsType<Ok<InboxTriagePassDto>>((await Pass(store, advisor, [item.Id, other.Id, third.Id], new FakeTaskReferences(open))).Value).Value;

        Assert.Equal(2, pass.Duplicates.Count);
        Assert.Equal(("Fix the login page", "in progress"), (pass.Duplicates[0].TargetTitle, pass.Duplicates[0].TargetStatus));
        Assert.Equal(("Login button misaligned", (string?)null), (pass.Duplicates[1].TargetTitle, pass.Duplicates[1].TargetStatus));
    }

    /// <summary>An outcome card — Someday or Done now — names nothing outside the
    /// item, so it comes back as the advisor read it.</summary>
    [Fact]
    public async Task An_outcome_card_comes_back_as_read()
    {
        var (store, item, _) = Inbox();
        var advisor = new FakeTriageAdvisor
        {
            Advice = InboxTriageAdviceDto.None(item.Id) with { Outcome = new InboxTriageOutcomeDto(InboxClarifyOutcome.DoneNow, "Two minutes.") },
        };

        var advice = Assert.IsType<Ok<InboxTriageAdviceDto>>((await Advise(store, advisor, item.Id)).Value).Value;

        Assert.Equal(new InboxTriageOutcomeDto(InboxClarifyOutcome.DoneNow, "Two minutes."), advice.Outcome);
        Assert.True(advice.HasCards);
    }

    /// <summary>Someday and Done now proposals come after every other kind, so an
    /// item an earlier proposal placed is not placed twice, and one for an item
    /// outside the pass is dropped.</summary>
    [Fact]
    public async Task Outcome_proposals_are_held_to_the_pass_and_place_each_item_once()
    {
        var (store, item, other) = Inbox();
        var third = Items.Manual("Learn the cello");
        store.Seed(third);
        var advisor = new FakeTriageAdvisor
        {
            Pass = new InboxTriagePassDto([], [], [], [], [new InboxTriageArchiveDto(item.Id, "Old.", 0.9)], [])
            {
                Outcomes =
                [
                    new InboxTriageOutcomeProposalDto(item.Id, InboxClarifyOutcome.DoneNow, "Placed already.", 0.9),
                    new InboxTriageOutcomeProposalDto(third.Id, InboxClarifyOutcome.Someday, "One day.", 1.4),
                    new InboxTriageOutcomeProposalDto(Guid.CreateVersion7(), InboxClarifyOutcome.Someday, "Unknown.", 0.9),
                ],
            },
        };

        var pass = Assert.IsType<Ok<InboxTriagePassDto>>((await Pass(store, advisor, [item.Id, other.Id, third.Id])).Value).Value;

        var kept = Assert.Single(pass.Outcomes);
        Assert.Equal((third.Id, InboxClarifyOutcome.Someday, 1.0), (kept.ItemId, kept.Outcome, kept.Confidence));
        Assert.Equal([other.Id], pass.Unplaced);
    }

    [Fact]
    public async Task A_failed_pass_is_passed_through()
    {
        var (store, item, _) = Inbox();
        var advisor = new FakeTriageAdvisor { FailWith = InboxErrors.TriageFailed("timed out") };

        var result = await Pass(store, advisor, [item.Id]);

        Assert.Equal("inbox.triage.failed", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    private static (InMemoryInboxStore Store, InboxItem Item, InboxItem Other) Inbox()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual("Login page returns a server error");
        var other = Items.Manual("Login button misaligned");
        store.Seed(item);
        store.Seed(other);
        return (store, item, other);
    }

    private static InboxTaskReferenceDto Task(string title, bool isOpen, string? status = null) =>
        new(Guid.NewGuid(), null, title, ["acme/web"], [], [], IsOpen: isOpen, Status: status);

    private static Task<Result<InboxTriageAdviceDto>> Advise(
        InMemoryInboxStore store,
        IInboxTriageAdvisor? advisor,
        Guid id,
        IInboxTaskReferences? tasks = null) =>
        new AdviseTriageQueryHandler(store, store, tasks, advisor)
            .Handle(new AdviseTriageQuery(id, Repositories), TestContext.Current.CancellationToken);

    private static Task<Result<InboxTriagePassDto>> Pass(
        InMemoryInboxStore store,
        IInboxTriageAdvisor? advisor,
        IReadOnlyList<Guid> ids,
        IInboxTaskReferences? tasks = null) =>
        new ProposeTriagePassQueryHandler(store, store, tasks, advisor)
            .Handle(new ProposeTriagePassQuery(ids, Repositories), TestContext.Current.CancellationToken);
}

/// <summary>A triage advisor that answers whatever the test set, and
/// remembers what it was asked.</summary>
internal sealed class FakeTriageAdvisor : IInboxTriageAdvisor
{
    public bool IsAvailable { get; set; } = true;

    public InboxTriageAdviceDto? Advice { get; set; }

    public InboxTriagePassDto Pass { get; set; } = InboxTriagePassDto.Nothing;

    public Error? FailWith { get; set; }

    public List<(InboxTriageItemDto Item, InboxTriageContextDto Context)> AdviceRequests { get; } = [];

    public List<(IReadOnlyList<InboxTriageItemDto> Items, InboxTriageContextDto Context)> PassRequests { get; } = [];

    public Task<Result<InboxTriageAdviceDto>> AdviseAsync(InboxTriageItemDto item, InboxTriageContextDto context, CancellationToken cancellationToken = default)
    {
        AdviceRequests.Add((item, context));

        return Task.FromResult(FailWith is { } error
            ? Result.Failure<InboxTriageAdviceDto>(error)
            : Result.Success(Advice ?? InboxTriageAdviceDto.None(item.Id)));
    }

    public Task<Result<InboxTriagePassDto>> ProposePassAsync(IReadOnlyList<InboxTriageItemDto> items, InboxTriageContextDto context, CancellationToken cancellationToken = default)
    {
        PassRequests.Add((items, context));

        return Task.FromResult(FailWith is { } error
            ? Result.Failure<InboxTriagePassDto>(error)
            : Result.Success(Pass));
    }
}
