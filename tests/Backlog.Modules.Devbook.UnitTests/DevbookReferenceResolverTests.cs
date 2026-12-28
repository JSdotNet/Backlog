using Backlog.Modules.Devbook.FileSystem.Scenarios;
using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// <see cref="DevbookReferenceResolver"/>: what a task's Devbook reference points
/// at, one test per state, from the database and — where there is none — from
/// the Markdown.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookReferenceResolverTests : IDisposable
{
    private const string Alias = "backlog";

    private const string TasksPage = ".devbook/domain/tasks/domain.md";

    private const string TasksMarkdown = """
        # Tasks

        ```meta
        status: active
        ```

        What a task is.

        ## Task item

        ```meta
        status: draft
        ```

        The aggregate.

        ### Sub-items

        The steps.
        """;

    private const string BuildingBlocksPage = ".devbook/" + DevbookPaths.ArchitectureArea + "/05-building-block-view.md";

    private const string BuildingBlocksMarkdown = """
        # Building block view

        ## Level 1

        The whole.
        """;

    private readonly TemporaryDirectory _temp = new("backlog-devbook-references");

    public DevbookReferenceResolverTests()
    {
        Write(TasksPage, TasksMarkdown);
        Write(BuildingBlocksPage, BuildingBlocksMarkdown);
    }

    // --- from the database ----------------------------------------------------

    [Fact]
    public async Task A_chapter_answers_with_its_heading_and_status()
    {
        BuildDatabase();

        var answer = await ResolveOne($"{TasksPage}#task-item");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal("Task item", answer.Title);
        Assert.Equal("draft", answer.Status);
        Assert.Equal(TasksPage, answer.Path);
        Assert.Equal("task-item", answer.Anchor);
        Assert.Equal("domain", answer.Folder);
        Assert.False(answer.IsBroken);
    }

    [Fact]
    public async Task A_page_answers_with_its_title_and_no_status()
    {
        BuildDatabase();

        var answer = await ResolveOne(TasksPage);

        Assert.Equal(DevbookReferenceState.Page, answer.State);
        Assert.Equal("Tasks", answer.Title);
        Assert.Null(answer.Status);
        Assert.Null(answer.Anchor);
        Assert.Equal("domain", answer.Folder);
    }

    /// <summary>The database is asked first: a file deleted since the build still
    /// answers from its rows, which is what makes the answer cheap.</summary>
    [Fact]
    public async Task The_database_answers_before_the_file_is_read()
    {
        BuildDatabase();
        File.Delete(FullPath(TasksPage));

        var answer = await ResolveOne($"{TasksPage}#sub-items");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal("Sub-items", answer.Title);
        Assert.Null(answer.Status);
    }

    [Fact]
    public async Task A_slug_no_heading_has_is_an_unknown_heading_titled_by_its_page()
    {
        BuildDatabase();

        var answer = await ResolveOne($"{TasksPage}#renamed-away");

        Assert.Equal(DevbookReferenceState.UnknownHeading, answer.State);
        Assert.Equal("Tasks", answer.Title);
        Assert.Null(answer.Status);
        Assert.True(answer.IsBroken);
    }

    [Fact]
    public async Task A_page_nobody_wrote_is_an_unknown_page()
    {
        BuildDatabase();

        var answer = await ResolveOne(".devbook/domain/tasks/gone.md#anything");

        Assert.Equal(DevbookReferenceState.UnknownPage, answer.State);
        Assert.Equal(".devbook/domain/tasks/gone.md#anything", answer.Title);
        Assert.Equal("domain", answer.Folder);
        Assert.True(answer.IsBroken);
    }

    /// <summary>An anchor typed the way the heading reads, rather than as its
    /// slug, still finds it — a person writes what they see.</summary>
    [Fact]
    public async Task An_anchor_matches_without_regard_to_case_or_slugging()
    {
        BuildDatabase();

        var answers = await Resolver().ResolveAsync(
            Alias,
            [$"{TasksPage}#Task-Item", $"{TasksPage}#Task item"],
            TestContext.Current.CancellationToken);

        Assert.All(answers, answer =>
        {
            Assert.Equal(DevbookReferenceState.Chapter, answer.State);
            Assert.Equal("Task item", answer.Title);
        });
    }

    /// <summary>The root layout's spelling of a page and the devbook layout's are
    /// one page.</summary>
    [Fact]
    public async Task The_root_layout_spelling_of_a_path_finds_the_same_page()
    {
        BuildDatabase();

        var answer = await ResolveOne(".domain/tasks/domain.md#task-item");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal("draft", answer.Status);
        Assert.Equal("domain", answer.Folder);
    }

    [Fact]
    public async Task The_written_forms_a_task_accepts_are_read_the_same_way()
    {
        BuildDatabase();

        var answer = await ResolveOne(@"[./.devbook\domain\tasks\domain.md#task-item]");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal(TasksPage, answer.Path);
        Assert.Equal(@"[./.devbook\domain\tasks\domain.md#task-item]", answer.Reference);
    }

    // --- outside the devbook, and nobody to ask -------------------------------

    [Fact]
    public async Task A_path_under_no_devbook_folder_is_outside_the_devbook()
    {
        BuildDatabase();
        Write("src/README.md", "# Source\n");

        var answer = await ResolveOne("src/README.md");

        Assert.Equal(DevbookReferenceState.OutsideDevbook, answer.State);
        Assert.Equal("src/README.md", answer.Title);
        Assert.Null(answer.Folder);
        Assert.True(answer.IsBroken);
    }

    /// <summary>A switched-off folder is not one the repository adopted.</summary>
    [Fact]
    public async Task A_path_under_a_switched_off_folder_is_outside_the_devbook()
    {
        BuildDatabase();

        var resolver = new DevbookReferenceResolver(new FolderSource(_temp.Path, disabled: ".arc42"));
        var answers = await resolver.ResolveAsync(Alias, [BuildingBlocksPage], TestContext.Current.CancellationToken);

        Assert.Equal(DevbookReferenceState.OutsideDevbook, Assert.Single(answers).State);
    }

    [Fact]
    public async Task Without_a_repository_every_reference_is_unverified()
    {
        BuildDatabase();

        var answers = await Resolver().ResolveAsync(
            null,
            [TasksPage, $"{TasksPage}#task-item"],
            TestContext.Current.CancellationToken);

        Assert.All(answers, answer =>
        {
            Assert.Equal(DevbookReferenceState.Unverified, answer.State);
            Assert.False(answer.IsBroken);
        });
        Assert.Equal("task-item", answers[1].Anchor);
    }

    [Fact]
    public async Task A_value_that_is_no_reference_is_an_unknown_page_rather_than_a_failure()
    {
        var answers = await Resolver().ResolveAsync(Alias, ["readme", "", "#only-an-anchor"], TestContext.Current.CancellationToken);

        Assert.Equal(3, answers.Count);
        Assert.All(answers, answer => Assert.Equal(DevbookReferenceState.UnknownPage, answer.State));
        Assert.Equal("readme", answers[0].Title);
    }

    [Fact]
    public async Task Answers_keep_the_order_they_were_asked_in()
    {
        BuildDatabase();

        string[] asked = [BuildingBlocksPage, "src/x.md", $"{TasksPage}#task-item"];
        var answers = await Resolver().ResolveAsync(Alias, asked, TestContext.Current.CancellationToken);

        Assert.Equal(asked, answers.Select(answer => answer.Reference));
    }

    // --- with no database -----------------------------------------------------

    [Fact]
    public async Task Without_a_database_a_chapter_is_read_from_its_file_with_its_status()
    {
        var answer = await ResolveOne($"{TasksPage}#task-item");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal("Task item", answer.Title);
        Assert.Equal("draft", answer.Status);
        Assert.Equal("domain", answer.Folder);
    }

    /// <summary>Devbook contract 38 spells a <c>tech/</c> or <c>ai/</c> rating
    /// <c>rating</c>; the file read answers it as the chapter's status.</summary>
    [Fact]
    public async Task Without_a_database_a_tech_chapter_answers_its_rating_as_its_status()
    {
        const string page = ".devbook/tech/shared.md";
        Write(page, "# Shared\n\n```meta\nrating: adopted\ntype: layer\n```\n\n## Blazor\n\n```meta\nrating: trial\ntype: framework\n```\n");

        var answers = await Resolver().ResolveAsync(Alias, [page, $"{page}#blazor"], TestContext.Current.CancellationToken);

        Assert.Equal(
            [(DevbookReferenceState.Page, (string?)null), (DevbookReferenceState.Chapter, "trial")],
            answers.Select(answer => (answer.State, answer.Status)));
    }

    [Fact]
    public async Task Without_a_database_a_page_and_its_unknown_heading_are_read_from_the_file()
    {
        var answers = await Resolver().ResolveAsync(
            Alias,
            [BuildingBlocksPage, $"{BuildingBlocksPage}#level-2", ".devbook/arc42/missing.md"],
            TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                (DevbookReferenceState.Page, "Building block view"),
                (DevbookReferenceState.UnknownHeading, "Building block view"),
                (DevbookReferenceState.UnknownPage, ".devbook/arc42/missing.md")
            ],
            answers.Select(answer => (answer.State, answer.Title)));
        Assert.All(answers, answer => Assert.Equal("arc42", answer.Folder));
    }

    /// <summary>A folder that cannot be read right now — a branch not fetched yet —
    /// says nothing about whether the page is there.</summary>
    [Fact]
    public async Task Without_a_database_or_a_readable_folder_a_reference_is_unverified()
    {
        var resolver = new DevbookReferenceResolver(new FolderSource(_temp.Path, available: false));

        var answers = await resolver.ResolveAsync(Alias, [$"{TasksPage}#task-item"], TestContext.Current.CancellationToken);

        var answer = Assert.Single(answers);
        Assert.Equal(DevbookReferenceState.Unverified, answer.State);
        Assert.Equal("domain", answer.Folder);
        Assert.False(answer.IsBroken);
    }

    /// <summary>A note in the owner's Brain (local ADR 0092 §13) is never looked
    /// up in the repository's devbook, even one with a database that could answer: it
    /// comes back marked as a Brain note nobody here looked at, its path the note's
    /// path inside the Brain.</summary>
    [Fact]
    public async Task A_brain_address_is_never_looked_up_in_the_repository_devbook()
    {
        BuildDatabase();

        var answers = await Resolver().ResolveAsync(Alias, ["#brain:projects/sync.md#later", TasksPage], TestContext.Current.CancellationToken);

        Assert.Collection(
            answers,
            brain =>
            {
                Assert.True(brain.IsBrainNote);
                Assert.Equal(DevbookReferenceState.Unverified, brain.State);
                Assert.Equal("projects/sync.md", brain.Path);
                Assert.Equal("later", brain.Anchor);
                Assert.Null(brain.Folder);
                Assert.False(brain.IsBroken);
            },
            page =>
            {
                Assert.False(page.IsBrainNote);
                Assert.Equal(DevbookReferenceState.Page, page.State);
            });
    }

    // --- the picker -----------------------------------------------------------

    [Fact]
    public async Task The_targets_are_each_page_then_its_chapters_in_reading_order()
    {
        BuildDatabase();

        var targets = await Resolver().ListTargetsAsync(Alias, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new DevbookReferenceTarget(TasksPage, "Tasks", "domain", 0, null),
                new DevbookReferenceTarget($"{TasksPage}#task-item", "Task item", "domain", 2, "draft"),
                new DevbookReferenceTarget($"{TasksPage}#sub-items", "Sub-items", "domain", 3, null),
                new DevbookReferenceTarget(BuildingBlocksPage, "Building block view", "arc42", 0, null),
                new DevbookReferenceTarget($"{BuildingBlocksPage}#level-1", "Level 1", "arc42", 2, null)
            ],
            Order(targets));
    }

    [Fact]
    public async Task There_are_no_targets_without_a_database_or_a_repository()
    {
        Assert.Empty(await Resolver().ListTargetsAsync(Alias, TestContext.Current.CancellationToken));

        BuildDatabase();

        Assert.Empty(await Resolver().ListTargetsAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_switched_off_folder_offers_no_targets()
    {
        BuildDatabase();

        var resolver = new DevbookReferenceResolver(new FolderSource(_temp.Path, disabled: ".arc42"));
        var targets = await resolver.ListTargetsAsync(Alias, TestContext.Current.CancellationToken);

        Assert.NotEmpty(targets);
        Assert.All(targets, target => Assert.Equal("domain", target.Folder));
    }

    /// <summary>The folders come in the generator's own order (arc42 before
    /// domain); the test asserts each folder's run rather than which folder
    /// leads, so it says what the picker relies on.</summary>
    private static IEnumerable<DevbookReferenceTarget> Order(IReadOnlyList<DevbookReferenceTarget> targets) =>
        targets.GroupBy(target => target.Folder).OrderByDescending(group => group.Key).SelectMany(group => group);

    // --- off the caller's thread ----------------------------------------------

    /// <summary>
    /// The picker asks from the render, on the UI's dispatcher, and the database
    /// work behind an answer — opening the file, the outline, every page's
    /// headings — used to run right there, before the first await. It runs on the
    /// thread pool now, so nothing the adapter does touches the folder port on the
    /// caller's synchronization context.
    /// </summary>
    [Fact]
    public async Task Listing_targets_does_its_work_off_the_caller_s_context()
    {
        BuildDatabase();
        var source = new FolderSource(_temp.Path);

        var targets = await OnMarkedContext(() => new DevbookReferenceResolver(source).ListTargetsAsync(Alias, TestContext.Current.CancellationToken));

        Assert.NotEmpty(targets);
        Assert.NotEmpty(source.Contexts);
        Assert.DoesNotContain(source.Contexts, context => context is MarkedContext);
    }

    [Fact]
    public async Task Resolving_does_its_work_off_the_caller_s_context()
    {
        BuildDatabase();
        var source = new FolderSource(_temp.Path);

        var answers = await OnMarkedContext(() => new DevbookReferenceResolver(source).ResolveAsync(Alias, [$"{TasksPage}#task-item"], TestContext.Current.CancellationToken));

        Assert.Equal(DevbookReferenceState.Chapter, Assert.Single(answers).State);
        Assert.NotEmpty(source.Contexts);
        Assert.DoesNotContain(source.Contexts, context => context is MarkedContext);
    }

    [Fact]
    public async Task A_cancelled_question_is_not_answered()
    {
        BuildDatabase();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Resolver().ListTargetsAsync(Alias, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Resolver().ResolveAsync(Alias, [TasksPage], cancelled.Token));
    }

    /// <summary>Every page's headings in one query: the same rows, in the same
    /// order, as asking page by page.</summary>
    [Fact]
    public void The_database_answers_every_page_s_headings_at_once()
    {
        BuildDatabase();
        var location = DevbookDatabaseLocation.ForRepositoryRoot(_temp.Path);
        Assert.NotNull(location);

        using var database = DevbookDatabase.TryOpen(location);
        Assert.NotNull(database);

        var all = database.ChapterHeadings();

        Assert.Equal([BuildingBlocksPage, TasksPage], all.Select(group => group.Key).Order(StringComparer.Ordinal));
        foreach (var page in all)
        {
            Assert.Equal(
                database.Chapters(page.Key).Select(row => (row.Slug, row.Level, row.Title, row.Status)),
                page.Select(row => (row.Slug, row.Level, row.Title, row.Status)));
        }
    }

    private static async Task<T> OnMarkedContext<T>(Func<Task<T>> ask)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new MarkedContext());
        Task<T> pending;
        try
        {
            pending = ask();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        return await pending;
    }

    /// <summary>The caller's context, recognisable when the folder port is asked
    /// on it.</summary>
    private sealed class MarkedContext : SynchronizationContext;

    // --- scenario parts -------------------------------------------------------

    private const string ScenarioPagePath = ".devbook/domain/work/scenarios.md";

    private const string JourneyAddress = ScenarioPagePath + "#set-up-and-fill-the-backlog";

    private const string RunPath = ".devbook/domain/work/scenarios/set-up-and-fill-the-backlog/run.json";

    private const string ScenarioMarkdown = """
        # Scenarios

        ```meta
        type: scenarios
        ```

        ## Set up and fill the backlog

        ```meta
        type: scenario
        ```

        ### Statuses are set up
        - **Given** a product "Webshop"

        ### An item is moved
        - **When** I drag it to "Doing"
        """;

    private const string RequirementsPath = ".devbook/domain/work/requirements.md";

    private const string RequirementsMarkdown = """
        # Requirements

        ## Requirement: Columns follow the status order

        ```meta
        type: requirement
        ```

        ### Scenario: Statuses are set up

        Proved by: scenarios.md#statuses-are-set-up

        ### Scenario: An item is moved

        Proved by: ./scenarios.md#an-item-is-moved
        """;

    /// <summary>The journey's signature now, as the run reporter would have
    /// recorded it.</summary>
    private string CurrentSignature() =>
        ScenarioSignature.OfJourney(
            Assert.Single(ScenarioPageParser.ParseFile(ScenarioMarkdown, ScenarioPagePath).Scenarios),
            _temp.Path,
            ScenarioPageParser.ScenarioFolder);

    private void WriteRun(string signature, string first, string second, string journey = JourneyAddress) =>
        Write(RunPath, $$"""
            {
              "version": 3,
              "journey": "{{journey}}",
              "signature": "{{signature}}",
              "ranAt": "2026-10-07T08:30:00Z",
              "parts": [
                { "title": "Statuses are set up", "anchor": "statuses-are-set-up", "outcome": "{{first}}" },
                { "title": "An item is moved", "anchor": "an-item-is-moved", "outcome": "{{second}}" }
              ]
            }
            """);

    [Fact]
    public async Task A_part_of_a_scenario_page_answers_with_its_run_state()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun(CurrentSignature(), "passed", "failed");

        var answer = await ResolveOne($"{ScenarioPagePath}#an-item-is-moved");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        var part = Assert.Single(answer.ScenarioParts);
        Assert.Equal($"{ScenarioPagePath}#an-item-is-moved", part.Reference);
        Assert.Equal("An item is moved", part.Title);
        Assert.Equal("Set up and fill the backlog", part.PageTitle);
        Assert.Equal("set-up-and-fill-the-backlog", part.Stem);
        Assert.Equal(ScenarioPartState.Failed, part.State);
        Assert.Equal(new DateTimeOffset(2026, 10, 7, 8, 30, 0, TimeSpan.Zero), part.LastRun);
    }

    private void WriteRunFailingOnStep(string signature, int step) =>
        Write(RunPath, $$"""
            {
              "version": 3,
              "journey": "{{JourneyAddress}}",
              "signature": "{{signature}}",
              "ranAt": "2026-10-07T08:30:00Z",
              "parts": [
                { "title": "Statuses are set up", "anchor": "statuses-are-set-up", "outcome": "passed" },
                { "title": "An item is moved", "anchor": "an-item-is-moved", "outcome": "failed",
                  "failure": { "step": {{step}}, "message": "expected the card in Doing" } }
              ]
            }
            """);

    [Fact]
    public async Task A_failed_part_carries_the_step_its_run_stopped_on()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRunFailingOnStep(CurrentSignature(), 1);

        var answer = await ResolveOne(ScenarioPagePath);

        Assert.Equal(
            [("statuses-are-set-up", (int?)null), ("an-item-is-moved", 1)],
            answer.ScenarioParts.Select(part => (part.Anchor, part.FailedStep)));
    }

    /// <summary>A step recorded against an older page names a step that may no
    /// longer be there, so a stale part carries none.</summary>
    [Fact]
    public async Task A_stale_part_carries_no_failed_step()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRunFailingOnStep("00000000", 1);

        var answer = await ResolveOne($"{ScenarioPagePath}#an-item-is-moved");

        var part = Assert.Single(answer.ScenarioParts);
        Assert.Equal(ScenarioPartState.Stale, part.State);
        Assert.Null(part.FailedStep);
    }

    /// <summary>The evidence ref's run is the record: it is fetched and read before
    /// the run beside the scenarios file.</summary>
    [Fact]
    public async Task A_run_published_on_the_evidence_ref_is_read_before_the_chapter_s_own()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun(CurrentSignature(), "passed", "failed");
        var evidenceRoot = Path.Combine(_temp.Path, "evidence-snapshot");
        var publishedRun = "3f9c2e1/journeys/" + RunPath;
        WriteEvidenceRun(evidenceRoot, publishedRun, JourneyAddress);
        var source = new FolderSource(_temp.Path) { Evidence = new DevbookEvidence(Alias, DevbookEvidence.DefaultRef, "e1e2e3e4e5", evidenceRoot, [publishedRun, "3f9c2e1/manifest.json"]) };

        var answer = Assert.Single(await new DevbookReferenceResolver(source).ResolveAsync(Alias, [ScenarioPagePath], TestContext.Current.CancellationToken));

        Assert.All(answer.ScenarioParts, part => Assert.Equal(ScenarioPartState.Passed, part.State));
        Assert.Equal(Path.Combine(evidenceRoot, publishedRun.Replace('/', Path.DirectorySeparatorChar)), Assert.Single(source.EvidenceRequests));
    }

    /// <summary>A repository whose evidence holds no run for the journey — or one of
    /// another journey — reads the run beside its scenarios file, as before.</summary>
    [Theory]
    [InlineData("other/journeys/.devbook/domain/billing/scenarios/pay/run.json", JourneyAddress)]
    [InlineData("3f9c2e1/journeys/" + RunPath, ".devbook/domain/billing/scenarios.md#set-up-and-fill-the-backlog")]
    public async Task Without_a_published_run_for_the_journey_the_chapter_s_own_run_answers(string publishedRun, string publishedJourney)
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun(CurrentSignature(), "passed", "failed");
        var evidenceRoot = Path.Combine(_temp.Path, "evidence-snapshot");
        WriteEvidenceRun(evidenceRoot, publishedRun, publishedJourney);
        var source = new FolderSource(_temp.Path) { Evidence = new DevbookEvidence(Alias, DevbookEvidence.DefaultRef, "e1e2e3e4e5", evidenceRoot, [publishedRun]) };

        var answer = Assert.Single(await new DevbookReferenceResolver(source).ResolveAsync(Alias, [$"{ScenarioPagePath}#an-item-is-moved"], TestContext.Current.CancellationToken));

        Assert.Equal(ScenarioPartState.Failed, Assert.Single(answer.ScenarioParts).State);
    }

    private void WriteEvidenceRun(string evidenceRoot, string relative, string journey)
    {
        var file = Path.Combine(evidenceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $$"""
            {
              "version": 3,
              "journey": "{{journey}}",
              "signature": "{{CurrentSignature()}}",
              "ranAt": "2026-12-01T03:17:00Z",
              "parts": [
                { "title": "Statuses are set up", "anchor": "statuses-are-set-up", "outcome": "passed" },
                { "title": "An item is moved", "anchor": "an-item-is-moved", "outcome": "passed" }
              ]
            }
            """);
    }

    [Fact]
    public async Task A_whole_scenario_page_stands_for_every_part()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun(CurrentSignature(), "passed", "passed");

        var answer = await ResolveOne(ScenarioPagePath);

        Assert.Equal(["statuses-are-set-up", "an-item-is-moved"], answer.ScenarioParts.Select(part => part.Anchor));
        Assert.All(answer.ScenarioParts, part => Assert.Equal(ScenarioPartState.Passed, part.State));
        Assert.True(ScenarioAcceptance.From([answer]).IsProved);
    }

    /// <summary>Requirement "A part passes only on the journey as it stands",
    /// .devbook/domain/work/requirements.task.md. A part that passed on a page edited
    /// since is stale, not passed — so the entry is not proved — and carries no step.
    /// The open task lists its parts from this answer.</summary>
    [Fact]
    public async Task A_journey_edited_since_its_run()
    {
        // Given a part whose last run passed before its journey was edited: the run
        // recorded a signature the journey no longer has
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun("00000000", "passed", "passed");

        // When the open task lists its parts
        var answer = await ResolveOne(ScenarioPagePath);

        // Then the part reads stale and shows no step
        Assert.All(answer.ScenarioParts, part => Assert.Equal(ScenarioPartState.Stale, part.State));
        Assert.All(answer.ScenarioParts, part => Assert.Null(part.FailedStep));
        Assert.False(ScenarioAcceptance.From([answer]).IsProved);
    }

    [Fact]
    public async Task A_scenario_page_with_no_run_has_parts_never_run()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);

        var answer = await ResolveOne($"{ScenarioPagePath}#statuses-are-set-up");

        var part = Assert.Single(answer.ScenarioParts);
        Assert.Equal(ScenarioPartState.NeverRun, part.State);
        Assert.Null(part.LastRun);
    }

    [Fact]
    public async Task A_requirement_stands_for_the_parts_its_proved_by_lines_name()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        Write(RequirementsPath, RequirementsMarkdown);
        WriteRun(CurrentSignature(), "passed", "failed");

        var answer = await ResolveOne($"{RequirementsPath}#requirement-columns-follow-the-status-order");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal(
            [("statuses-are-set-up", ScenarioPartState.Passed), ("an-item-is-moved", ScenarioPartState.Failed)],
            answer.ScenarioParts.Select(part => (part.Anchor, part.State)));
    }

    [Fact]
    public async Task A_part_named_by_a_page_and_by_a_requirement_counts_once()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        Write(RequirementsPath, RequirementsMarkdown);
        WriteRun(CurrentSignature(), "passed", "passed");

        var answers = await Resolver().ResolveAsync(
            Alias,
            [$"{ScenarioPagePath}#statuses-are-set-up", $"{RequirementsPath}#requirement-columns-follow-the-status-order"],
            TestContext.Current.CancellationToken);

        var acceptance = ScenarioAcceptance.From(answers);
        Assert.Equal(2, acceptance.Total);
        Assert.Equal("2 of 2 passing", acceptance.Summary);
        Assert.True(acceptance.IsProved);
    }

    [Fact]
    public async Task An_ordinary_chapter_and_a_page_outside_the_domain_stand_for_no_part()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);

        var answers = await Resolver().ResolveAsync(
            Alias,
            [$"{TasksPage}#task-item", BuildingBlocksPage, $"{ScenarioPagePath}#renamed-away"],
            TestContext.Current.CancellationToken);

        Assert.All(answers, answer => Assert.Empty(answer.ScenarioParts));
    }

    /// <summary>A bare <c>scenarios.md</c> is the requirement's own context's, as
    /// devbook's checker resolves it — never a file looked up by name, which every
    /// context's scenarios file would make ambiguous.</summary>
    [Fact]
    public async Task A_bare_scenarios_file_is_the_requirement_s_own_context_s()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        Write(".devbook/domain/other/scenarios.md", ScenarioMarkdown);
        Write(RequirementsPath, RequirementsMarkdown);
        WriteRun(CurrentSignature(), "passed", "passed");

        var answer = await ResolveOne($"{RequirementsPath}#requirement-columns-follow-the-status-order");

        Assert.Equal(["statuses-are-set-up", "an-item-is-moved"], answer.ScenarioParts.Select(part => part.Anchor));
        Assert.All(answer.ScenarioParts, part => Assert.Equal(ScenarioPagePath, part.PagePath));
    }

    /// <summary>A requirement in one context may be proved by another's journey,
    /// through a path from its own folder.</summary>
    [Fact]
    public async Task A_pointer_into_another_context_s_scenarios_file_is_followed()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        Write(".devbook/domain/board/requirements.md", RequirementsMarkdown.Replace("Proved by: scenarios.md", "Proved by: ../work/scenarios.md", StringComparison.Ordinal));
        WriteRun(CurrentSignature(), "passed", "failed");

        var answer = await ResolveOne(".devbook/domain/board/requirements.md#requirement-columns-follow-the-status-order");

        // "../work/scenarios.md#…" lands in work/; "./scenarios.md#…" names board/'s, which has none.
        Assert.Equal([("statuses-are-set-up", ScenarioPartState.Passed)], answer.ScenarioParts.Select(part => (part.Anchor, part.State)));
    }

    /// <summary>A journey's anchor stands for every part of that journey and of no
    /// other in the same file.</summary>
    [Fact]
    public async Task A_journey_stands_for_its_own_parts()
    {
        Write(ScenarioPagePath, ScenarioMarkdown + "\n## Another journey\n\n```meta\ntype: scenario\n```\n\n### Something else\n- **Given** x\n");
        Write(".devbook/domain/work/scenarios/set-up-and-fill-the-backlog/run.json", "{ not json");

        var journey = await ResolveOne(JourneyAddress);
        var file = await ResolveOne(ScenarioPagePath);

        Assert.Equal(["statuses-are-set-up", "an-item-is-moved"], journey.ScenarioParts.Select(part => part.Anchor));
        Assert.Equal(["statuses-are-set-up", "an-item-is-moved", "something-else"], file.ScenarioParts.Select(part => part.Anchor));
        Assert.Equal(["set-up-and-fill-the-backlog", "set-up-and-fill-the-backlog", "another-journey"], file.ScenarioParts.Select(part => part.Stem));
    }

    [Fact]
    public async Task A_run_that_does_not_parse_leaves_the_parts_never_run()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        Write(RunPath, "{ not json");

        var answer = await ResolveOne(ScenarioPagePath);

        Assert.Equal(2, answer.ScenarioParts.Count);
        Assert.All(answer.ScenarioParts, part => Assert.Equal(ScenarioPartState.NeverRun, part.State));
    }

    /// <summary>A run that names another journey is not this journey's, whatever
    /// folder it was found in.</summary>
    [Fact]
    public async Task A_run_that_names_another_journey_is_not_this_journey_s()
    {
        Write(ScenarioPagePath, ScenarioMarkdown);
        WriteRun(CurrentSignature(), "passed", "passed", journey: ".devbook/domain/other/scenarios.md#set-up-and-fill-the-backlog");

        var answer = await ResolveOne($"{ScenarioPagePath}#statuses-are-set-up");

        Assert.Equal(ScenarioPartState.NeverRun, Assert.Single(answer.ScenarioParts).State);
    }

    /// <summary>A journey page of the contract before devbook's 32 holds no journey,
    /// so it stands for no part until the migration folds it into a scenarios file.</summary>
    [Fact]
    public async Task A_legacy_journey_page_stands_for_no_part()
    {
        const string legacy = ".devbook/domain/work/set-up-and-fill-the-backlog.md";
        Write(legacy, "# Set up and fill the backlog\n\n```meta\ntype: scenario\n```\n\n## Statuses are set up\n- **Given** a product\n");

        var answer = await ResolveOne(legacy);

        Assert.Empty(answer.ScenarioParts);
    }

    // --- the architecture folder's two names ----------------------------------

    /// <summary>A task keeps the path it was given; the page it named is found after the
    /// repository renames the folder, and the answer names where the page now is.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_task_reference_outlives_the_rename(bool fromDatabase)
    {
        Directory.Move(FullPath(".devbook/arc42"), FullPath(".devbook/architecture"));
        if (fromDatabase) BuildDatabase();

        var answer = await ResolveOne($"{BuildingBlocksPage}#level-1");

        Assert.Equal(DevbookReferenceState.Chapter, answer.State);
        Assert.Equal("Level 1", answer.Title);
        Assert.Equal($"{BuildingBlocksPage}#level-1", answer.Reference);
        Assert.Equal(".devbook/architecture/05-building-block-view.md", answer.Path);
        Assert.Equal("arc42", answer.Folder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_both_folders_a_reference_is_read_from_architecture(bool fromDatabase)
    {
        Write(".devbook/architecture/05-building-block-view.md", "# Building blocks, moved\n");
        if (fromDatabase) BuildDatabase();

        var answer = await ResolveOne(BuildingBlocksPage);

        Assert.Equal("Building blocks, moved", answer.Title);
        Assert.Equal(".devbook/architecture/05-building-block-view.md", answer.Path);
    }

    [Fact]
    public async Task The_targets_carry_the_architecture_folder_s_own_name()
    {
        Directory.Move(FullPath(".devbook/arc42"), FullPath(".devbook/architecture"));
        BuildDatabase();

        var targets = await Resolver().ListTargetsAsync(Alias, TestContext.Current.CancellationToken);

        Assert.Equal(
            [".devbook/architecture/05-building-block-view.md", ".devbook/architecture/05-building-block-view.md#level-1"],
            targets.Where(target => target.Folder == "arc42").Select(target => target.Reference));
    }

    // --- plumbing -------------------------------------------------------------

    private DevbookReferenceResolver Resolver() => new(new FolderSource(_temp.Path));

    private async Task<ResolvedDevbookReference> ResolveOne(string reference) =>
        Assert.Single(await Resolver().ResolveAsync(Alias, [reference], TestContext.Current.CancellationToken));

    private void BuildDatabase()
    {
        var target = DevbookDatabaseLocation.ForRepositoryRoot(_temp.Path);
        Assert.NotNull(target);
        Assert.True(DevbookDatabaseBuilder.Build(_temp.Path, target, TestContext.Current.CancellationToken));
    }

    private string FullPath(string relative) => _temp.Combine(relative.Replace('/', Path.DirectorySeparatorChar));

    private void Write(string relative, string text)
    {
        var file = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>One repository's folders on disk, resolved the way the product
    /// resolves an unconfigured folder: the devbook default, then the legacy root
    /// folder.</summary>
    // Differs from StubFolderSource: resolves the default then legacy folder and records each sync context.
    private sealed class FolderSource(string root, bool available = true, string? disabled = null) : IDevbookFolderSource
    {
        /// <summary>The repository's evidence source, or null for none.</summary>
        public DevbookEvidence? Evidence { get; init; }

        /// <summary>Every evidence file a reader asked to have on disk.</summary>
        public List<string> EvidenceRequests { get; } = [];

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(Evidence);

        public Task PrepareEvidenceFilesAsync(DevbookEvidence evidence, IReadOnlyCollection<string> fullPaths, CancellationToken cancellationToken = default)
        {
            lock (EvidenceRequests) EvidenceRequests.AddRange(fullPaths);
            return Task.CompletedTask;
        }

        /// <summary>The synchronization context each call into the port ran on.</summary>
        public List<SynchronizationContext?> Contexts { get; } = [];

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void NotifyContentChanged()
        {
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias)
        {
            lock (Contexts) Contexts.Add(SynchronizationContext.Current);

            return repositoryAlias is null
                ? []
                : [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key != disabled })];
        }

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
        {
            var setting = Folders(repositoryAlias).FirstOrDefault(folder => folder.Key == key);
            if (setting is null) return DevbookFolderLocation.Unavailable(key, "Not configured.");
            if (!available) return DevbookFolderLocation.Unavailable(key, "Not fetched yet.", folder: setting, pending: true);

            foreach (var candidate in setting.CandidatePaths)
            {
                var path = Path.Combine(root, candidate);
                if (Directory.Exists(path))
                {
                    return new DevbookFolderLocation(key, true, null, "JSdotNet/Backlog", setting, path, root, RepositoryAlias: repositoryAlias);
                }
            }

            return DevbookFolderLocation.Unavailable(key, "No such folder.", folder: setting);
        }
    }
}
