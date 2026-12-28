using Backlog.Modules.Work.Contracts.Tasks.Services;

using ModelContextProtocol;
using Backlog.Modules.Work.UnitTests.Plans.Mcp;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Tasks.Mcp;

/// <summary>
/// <c>set_devbook_references</c>, <c>list_devbook_references</c> and the
/// references <c>read_item</c> carries: an entry's pointers at Devbook pages and
/// chapters, written as a whole list and read back resolved.
/// </summary>
public class DevbookReferenceToolsTests
{
    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private const string Chapter = ".devbook/domain/tasks/domain.md#task-item";

    private const string Page = ".devbook/architecture/05-building-block-view.md";

    private static readonly ResolvedDevbookReference ChapterAnswer = new(
        Chapter, ".devbook/domain/tasks/domain.md", "task-item", DevbookReferenceState.Chapter, "Task item", "draft", "domain");

    private static readonly ResolvedDevbookReference PageAnswer = new(
        Page, Page, null, DevbookReferenceState.Page, "Building block view", null, "arc42");

    // --- set_devbook_references ----------------------------------------------

    [Fact]
    public async Task Setting_replaces_the_whole_list_and_answers_it_resolved()
    {
        var id = Guid.NewGuid();
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [".devbook/design/old.md"]));
        var resolver = new FakeDevbookReferenceResolver(ChapterAnswer, PageAnswer);
        var tools = Tools(entries, resolver);

        var answer = await tools.SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [Chapter, Page], cancellationToken: TestContext.Current.CancellationToken);

        var write = Assert.Single(entries.DevbookReferenceWrites);
        Assert.Equal(id, write.Id);
        Assert.Equal([Chapter, Page], write.References);

        Assert.Equal(id, answer.Id);
        Assert.Equal("JSdotNet/Backlog", answer.Repository);
        Assert.Equal(
            [
                new DevbookReferencePayload(Chapter, ".devbook/domain/tasks/domain.md", "task-item", "chapter", "Task item", "draft", "domain"),
                new DevbookReferencePayload(Page, Page, null, "page", "Building block view", null, "arc42")
            ],
            answer.References);

        // Resolved against the repository the caller named, by its alias.
        Assert.Equal("backlog", Assert.Single(resolver.Resolved).Alias);
    }

    /// <summary>A note in the owner's Brain (local ADR 0092 §13) comes back marked with
    /// the scope the knowledge read takes for the Brain, its path the note's path from
    /// the Brain's root — what <c>devbook_read_chapter</c> is handed as
    /// <c>chapterPath</c> under <c>#brain</c>. A repository chapter carries no
    /// scope.</summary>
    [Fact]
    public async Task A_brain_note_is_listed_with_the_brain_scope_and_its_note_path()
    {
        const string note = "#brain:projects/sync.md#later";
        var id = Guid.NewGuid();
        var tools = Tools(
            new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [note, Chapter])),
            new FakeDevbookReferenceResolver(
                ResolvedDevbookReference.BrainNote(note, DevbookReferenceState.Chapter, "Later"),
                ChapterAnswer));

        var answer = await tools.ListDevbookReferencesAsync(id, "JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Collection(
            answer.References,
            brain =>
            {
                Assert.Equal("#brain", brain.Scope);
                Assert.Equal("projects/sync.md", brain.Path);
                Assert.Equal("later", brain.Anchor);
                Assert.Equal("chapter", brain.State);
                Assert.Equal("Later", brain.Title);
                Assert.Null(brain.Folder);
            },
            chapter => Assert.Null(chapter.Scope));
    }

    /// <summary>What is resolved is what the entry now holds, not what was sent:
    /// the module drops repeats, and the answer has to say so.</summary>
    [Fact]
    public async Task The_answer_is_the_list_the_entry_kept()
    {
        var id = Guid.NewGuid();
        var tools = Tools(new FakeTaskItems(Entries.Entry("The one", id: id)), new FakeDevbookReferenceResolver(ChapterAnswer));

        var answer = await tools.SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [Chapter, Chapter], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([Chapter], answer.References.Select(reference => reference.Reference));
    }

    [Fact]
    public async Task An_empty_list_clears_them()
    {
        var id = Guid.NewGuid();
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [Chapter]));
        var tools = Tools(entries, new FakeDevbookReferenceResolver());

        var answer = await tools.SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(answer.References);
        Assert.Empty(Assert.Single(entries.DevbookReferenceWrites).References);
    }

    /// <summary>Existence is not checked on write: a page nobody wrote is kept and
    /// comes back marked as broken, so the caller sees it at once.</summary>
    [Fact]
    public async Task A_reference_to_nothing_is_kept_and_answered_as_broken()
    {
        var id = Guid.NewGuid();
        var tools = Tools(new FakeTaskItems(Entries.Entry("The one", id: id)), new FakeDevbookReferenceResolver());

        var answer = await tools.SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [".devbook/domain/gone.md"], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("unknown-page", Assert.Single(answer.References).State);
    }

    [Fact]
    public async Task A_value_naming_no_page_is_refused_with_the_modules_code()
    {
        var id = Guid.NewGuid();
        var tools = Tools(new FakeTaskItems(Entries.Entry("The one", id: id)), new FakeDevbookReferenceResolver());

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            tools.SetDevbookReferencesAsync(id, "JSdotNet/Backlog", ["readme"], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("entry.invalid_devbook_reference", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_entry_is_refused()
    {
        var tools = Tools(new FakeTaskItems(), new FakeDevbookReferenceResolver());

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            tools.SetDevbookReferencesAsync(Guid.NewGuid(), "JSdotNet/Backlog", [Chapter], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("entry.not_found", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>The repository is resolved before anything is written, so an
    /// <c>owner/name</c> nobody registered changes nothing.</summary>
    [Fact]
    public async Task An_unregistered_repository_is_refused_before_anything_is_written()
    {
        var id = Guid.NewGuid();
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id));
        var tools = Tools(entries, new FakeDevbookReferenceResolver());

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            tools.SetDevbookReferencesAsync(id, "Someone/Else", [Chapter], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains(RepositoryScope.NotFoundCode, failure.Message, StringComparison.Ordinal);
        Assert.Empty(entries.DevbookReferenceWrites);
    }

    // --- list_devbook_references ---------------------------------------------

    [Fact]
    public async Task Listing_answers_the_entrys_references_resolved_and_writes_nothing()
    {
        var id = Guid.NewGuid();
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [Chapter, ".devbook/domain/gone.md"]));
        var resolver = new FakeDevbookReferenceResolver(ChapterAnswer);
        var tools = Tools(entries, resolver);

        var answer = await tools.ListDevbookReferencesAsync(id, "JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(
            [("chapter", "Task item"), ("unknown-page", ".devbook/domain/gone.md")],
            answer.References.Select(reference => (reference.State, reference.Title)));
        Assert.Equal("backlog", Assert.Single(resolver.Resolved).Alias);
        Assert.Empty(entries.DevbookReferenceWrites);
        Assert.Empty(entries.Saves);
    }

    private const string ScenarioPage = ".devbook/domain/work/set-up-and-fill-the-backlog.md";

    private static ScenarioPartEvidence Part(string anchor, string title, ScenarioPartState state) =>
        new($"{ScenarioPage}#{anchor}", ScenarioPage, "Set up and fill the backlog", "set-up-and-fill-the-backlog", anchor, title, state,
            new DateTimeOffset(2026, 10, 7, 8, 30, 0, TimeSpan.Zero));

    [Fact]
    public async Task Setting_a_scenario_part_answers_it_with_its_run_state()
    {
        var id = Guid.NewGuid();
        var reference = $"{ScenarioPage}#an-item-is-moved";
        var resolver = new FakeDevbookReferenceResolver(
            new ResolvedDevbookReference(reference, ScenarioPage, "an-item-is-moved", DevbookReferenceState.Chapter, "An item is moved", null, "domain")
            {
                ScenarioParts = [Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed)]
            });
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id));

        var answer = await Tools(entries, resolver).SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [reference], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([reference], Assert.Single(entries.DevbookReferenceWrites).References);
        var part = Assert.Single(Assert.Single(answer.References).Parts!);
        Assert.Equal(
            new ScenarioPartPayload(reference, ScenarioPage, "Set up and fill the backlog", "set-up-and-fill-the-backlog", "an-item-is-moved",
                "An item is moved", "failed", new DateTimeOffset(2026, 10, 7, 8, 30, 0, TimeSpan.Zero)),
            part);
        Assert.Equal(new AcceptancePayload(0, 1, false, "0 of 1 passing"), answer.Acceptance);
    }

    /// <summary>Proved is a signal: listing a proved entry reads it and moves
    /// nothing — no save, so no status change.</summary>
    [Fact]
    public async Task Listing_a_proved_entry_says_so_and_leaves_its_status_alone()
    {
        var id = Guid.NewGuid();
        var resolver = new FakeDevbookReferenceResolver(
            new ResolvedDevbookReference(ScenarioPage, ScenarioPage, null, DevbookReferenceState.Page, "Set up and fill the backlog", null, "domain")
            {
                ScenarioParts =
                [
                    Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                    Part("an-item-is-moved", "An item is moved", ScenarioPartState.Passed)
                ]
            });
        var entries = new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [ScenarioPage]));

        var answer = await Tools(entries, resolver).ListDevbookReferencesAsync(id, "JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(["passed", "passed"], Assert.Single(answer.References).Parts!.Select(part => part.State));
        Assert.Equal(new AcceptancePayload(2, 2, true, "2 of 2 passing"), answer.Acceptance);
        Assert.Empty(entries.Saves);
        Assert.Empty(entries.DevbookReferenceWrites);
    }

    /// <summary>Each part answers in its own state, and a failed one says which
    /// step its run stopped on, so a caller can name where it broke without
    /// opening the run.</summary>
    [Fact]
    public async Task Listing_answers_every_part_state_and_the_failed_step()
    {
        var id = Guid.NewGuid();
        var resolver = new FakeDevbookReferenceResolver(
            new ResolvedDevbookReference(ScenarioPage, ScenarioPage, null, DevbookReferenceState.Page, "Set up and fill the backlog", null, "domain")
            {
                ScenarioParts =
                [
                    Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                    Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed) with { FailedStep = 2 },
                    Part("an-item-is-archived", "An item is archived", ScenarioPartState.Stale),
                    Part("an-item-is-restored", "An item is restored", ScenarioPartState.NeverRun) with { LastRun = null }
                ]
            });
        var tools = Tools(new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [ScenarioPage])), resolver);

        var answer = await tools.ListDevbookReferencesAsync(id, "JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(
            [("passed", (int?)null), ("failed", 2), ("stale", null), ("never-run", null)],
            Assert.Single(answer.References).Parts!.Select(part => (part.State, part.FailedStep)));
        Assert.Equal(new AcceptancePayload(1, 4, false, "1 of 4 passing"), answer.Acceptance);
    }

    [Fact]
    public async Task Setting_a_part_on_a_scenario_page_answers_its_failed_step()
    {
        var id = Guid.NewGuid();
        var reference = $"{ScenarioPage}#an-item-is-moved";
        var resolver = new FakeDevbookReferenceResolver(
            new ResolvedDevbookReference(reference, ScenarioPage, "an-item-is-moved", DevbookReferenceState.Chapter, "An item is moved", null, "domain")
            {
                ScenarioParts = [Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed) with { FailedStep = 1 }]
            });

        var answer = await Tools(new FakeTaskItems(Entries.Entry("The one", id: id)), resolver)
            .SetDevbookReferencesAsync(id, "JSdotNet/Backlog", [reference], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, Assert.Single(Assert.Single(answer.References).Parts!).FailedStep);
    }

    [Fact]
    public async Task References_that_stand_for_no_scenario_part_carry_no_acceptance()
    {
        var id = Guid.NewGuid();
        var tools = Tools(new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [Chapter])), new FakeDevbookReferenceResolver(ChapterAnswer));

        var answer = await tools.ListDevbookReferencesAsync(id, "JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(answer.References).Parts);
        Assert.Null(answer.Acceptance);
    }

    [Fact]
    public async Task Listing_an_unknown_entry_is_refused()
    {
        var tools = Tools(new FakeTaskItems(), new FakeDevbookReferenceResolver());

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            tools.ListDevbookReferencesAsync(Guid.NewGuid(), "JSdotNet/Backlog", TestContext.Current.CancellationToken));

        Assert.Contains("item.not_found", failure.Message, StringComparison.Ordinal);
    }

    // --- read_item ------------------------------------------------------------

    [Fact]
    public async Task Read_item_carries_the_references_as_stored()
    {
        var id = Guid.NewGuid();
        var tools = Tools(
            new FakeTaskItems(Entries.Entry("The one", id: id, devbookReferences: [Chapter, Page])),
            new FakeDevbookReferenceResolver());

        var answer = await tools.ReadItemAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal([Chapter, Page], answer.DevbookReferences);
        Assert.DoesNotContain("devbook", answer.Markdown, StringComparison.OrdinalIgnoreCase);
    }

    private static TrackerToolCalls Tools(FakeTaskItems entries, FakeDevbookReferenceResolver resolver) =>
        new(entries, new FakeRepositoryDirectory([Backlog]), resolver);
}
