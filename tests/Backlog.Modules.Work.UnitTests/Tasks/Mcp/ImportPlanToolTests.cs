using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Mcp;

using ModelContextProtocol;

namespace Backlog.Modules.Work.UnitTests.Tasks.Mcp;

/// <summary><c>import_plan</c>: its real Tool, Handler and the import behind them, over an in-memory store.</summary>
public sealed class ImportPlanToolTests
{
    private static readonly DateOnly Day = new(2026, 1, 1);

    private readonly InMemoryTaskRepository _store = new();
    private readonly FakeRepositoryDirectory _repositories = new([new TasksRepositoryRef("backlog", "JSdotNet", "Backlog")]);
    private readonly StubRoadmapPlanIntake _roadmap = new();

    [Fact]
    public async Task A_new_plan_creates_an_entry_per_step_and_answers_their_references()
    {
        var answer = await ImportAsync(
            "# One\n`prompt` `+myplan` `id:one`\n\n# Two\n`task` `!draft` `+myplan` `id:two` `after:one`\n",
            "JSdotNet/Backlog");

        Assert.Equal(2, answer.Created.Count);
        Assert.Equal([("One", "ready"), ("Two", "draft")], answer.Created.Entries.Select(entry => (entry.Title, entry.Status)));
        var two = _store.Entries[answer.Created.Entries[1].Id];
        Assert.Equal((EntryType.Task, "+myplan"), (two.Type, two.ImportPlanId));
        Assert.Equal([answer.Created.Entries[0].Id.ToString()], two.DependsOn);
        Assert.All(_store.Entries.Values, entry => Assert.Equal(["JSdotNet/Backlog"], entry.RepoIds));
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-names-what-it-did</remarks>
    [Fact]
    public async Task A_finished_step_listed_again()
    {
        // Given a done task whose step the new version lists as ready
        var first = await ImportAsync("# One\n`prompt` `+myplan` `id:one`\n");
        var id = Assert.Single(first.Created.Entries).Id;
        _store.Entries[id].OverrideStatus(EntryStatus.Done, Day);

        // When an agent imports that version
        var answer = await ImportAsync("# One\n`prompt` `!ready` `+myplan` `id:one`\n");

        // Then the task is still done, and the answer lists it as skipped, at done
        Assert.Equal(EntryStatus.Done, _store.Entries[id].Status);
        Assert.Equal(1, answer.Skipped.Count);
        Assert.Equal(new EntryRefPayload(id, "One", "done"), Assert.Single(answer.Skipped.Entries));
    }

    [Fact]
    public async Task A_later_version_answers_what_it_created_updated_and_archived()
    {
        var first = await ImportAsync("# Keep\n`prompt` `+myplan` `id:keep`\n\n# Drop\n`prompt` `+myplan` `id:drop`\n");

        var answer = await ImportAsync("# Kept\n`prompt` `+myplan` `id:keep`\n\n# New\n`prompt` `+myplan` `id:new`\n");

        Assert.Equal((1, 1, 1, 0), (answer.Created.Count, answer.Updated.Count, answer.Archived.Count, answer.Skipped.Count));
        Assert.Equal("New", Assert.Single(answer.Created.Entries).Title);
        Assert.Equal(new EntryRefPayload(first.Created.Entries[0].Id, "Kept", "ready"), Assert.Single(answer.Updated.Entries));
        Assert.Equal(new EntryRefPayload(first.Created.Entries[1].Id, "Drop", "archived"), Assert.Single(answer.Archived.Entries));
    }

    [Fact]
    public async Task The_answer_names_the_roadmaps_refusal_the_unresolved_after_and_an_archived_repository()
    {
        _repositories.SetArchived("JSdotNet/Backlog", archived: true);
        _roadmap.Answer = RoadmapIntakeResultDto.Refused("A circle.");

        var answer = await ImportAsync(
            "# The plan\n`plan` `+myplan` `id:item`\n\n# One\n`prompt` `+myplan` `id:one` `after:item` `repo:backlog`\n");

        Assert.Equal("A circle.", answer.Roadmap?.Refusal);
        Assert.Equal([new ImportPlanForAgent.UnresolvedDependency("one", "item")], answer.UnresolvedDependencies);
        Assert.Equal(["JSdotNet/Backlog"], answer.ArchivedRepositories);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-registers-no-repository</remarks>
    [Fact]
    public async Task A_repository_the_registry_does_not_hold()
    {
        // Given a plan with a step naming a repository the registry does not hold
        // When an agent imports it, then the import is refused and the registry holds no new one
        await RefusesAsync("# One\n`prompt` `+myplan` `id:one` `repo:newcomer`\n", null, RepositoryScope.NotFoundCode, "newcomer");
    }

    [Fact]
    public Task An_unknown_repository_argument_refuses_the_call() =>
        RefusesAsync("# One\n`prompt` `+myplan` `id:one` `repo:backlog`\n", "JSdotNet/Unknown", RepositoryScope.NotFoundCode, "JSdotNet/Unknown");

    /// <summary>A <c>plan</c> entry's <c>repo:</c> is held as written, so it is no reason to refuse.</summary>
    /// <remarks>Decision: local ADR 0096 §4</remarks>
    [Fact]
    public async Task A_plan_entrys_unknown_repository_is_not_refused_or_registered()
    {
        var answer = await ImportAsync("# The plan\n`plan` `+myplan` `repo:newcomer`\n\n# One\n`prompt` `+myplan` `id:one`\n");

        Assert.Equal(1, answer.Created.Count);
        Assert.Empty(_repositories.Registered);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    [Theory]
    [InlineData("# One\n`prompt` `+myplan` `id:one`\n\n# Two\nprompt +myplan id:two\n\nBody.\n", "`prompt` `+myplan` `id:two`")]
    [InlineData("# One\n`prompt` `+myplan` `id:one`\n\n# Two\nplan +myplan\n", "`plan` `+myplan`")]
    public async Task A_bare_metadata_line_in_any_entry_refuses_the_call_with_the_line_rewritten(string plan, string rewritten)
    {
        var message = await RefusesAsync(plan, null, TaskEntryErrorCodes.MetadataLineNotBackticked, "Two");

        Assert.Contains(rewritten, message, StringComparison.Ordinal);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    [Theory]
    [InlineData("# One\n`prompt` `+myplan` `id:one`\n\n# \n`prompt` `+myplan` `id:two`\n", "id:two")]
    [InlineData("# One\n`prompt` `+myplan` `id:one`\n\n#\n`prompt` `+myplan` `id:two`\n", "id:two")]
    [InlineData("# One\r\n`prompt` `+myplan` `id:one`\r\n\r\n#\r\n`prompt` `+myplan` `id:two`\r\n", "id:two")]
    [InlineData("# One\n`prompt` `+myplan` `id:one`\n\n# \n\nA body.\n", "Entry 2")]
    public async Task A_step_with_no_title(string plan, string named)
    {
        // Given a plan document with one step whose heading holds no title
        // When an agent imports it, then the import is refused and names that step
        await RefusesAsync(plan, null, "import.untitled_entry", named);
    }

    /// <summary>The second block is closed, but it opens behind a list marker, where the parser does not see it.</summary>
    [Theory]
    [InlineData("```\ncode\n")]
    [InlineData("- ```\n  code\n  ```\n")]
    public async Task A_step_whose_code_block_is_not_closed_refuses_the_call(string block)
    {
        var message = await RefusesAsync(
            $"# One\n`prompt` `+myplan` `id:one`\n\n{block}\n# Two\n`prompt` `+myplan` `id:two`\n",
            null,
            "import.unclosed_code_fence",
            "One");

        Assert.Contains("open and close on lines that start with ```", message, StringComparison.Ordinal);
    }

    /// <summary>A lone <c>#</c> or a heading inside a closed code block is code, not an entry.</summary>
    [Fact]
    public async Task A_closed_code_block_is_read_as_the_steps_body()
    {
        var answer = await ImportAsync("# One\n`prompt` `+myplan` `id:one`\n\n```\n#\n# comment\n```\n\n# Two\n`prompt` `+myplan` `id:two`\n");

        Assert.Equal(["One", "Two"], answer.Created.Entries.Select(entry => entry.Title));
    }

    [Theory]
    [InlineData("# Nameless\n`prompt` `+myplan`\n", "import.missing_item_id")]
    [InlineData("  ", "import.empty_plan")]
    public Task The_imports_own_refusal_reaches_the_caller(string plan, string code) => RefusesAsync(plan, null, code, "");

    private async Task<string> RefusesAsync(string plan, string? repository, string code, string named)
    {
        var failure = await Assert.ThrowsAsync<McpException>(() => ImportAsync(plan, repository));

        Assert.Contains(code, failure.Message, StringComparison.Ordinal);
        Assert.Contains(named, failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, _store.Writes);
        Assert.Empty(_repositories.Registered);
        Assert.Equal(0, _roadmap.Calls);
        return failure.Message;
    }

    private Task<ImportPlanForAgent.Response> ImportAsync(string plan, string? repository = null) =>
        new ImportPlanForAgent.Tool(new ImportPlanForAgent.Handler(new ImportPlanHandler(_store, _repositories, _roadmap), _repositories))
            .ImportPlanAsync(plan, repository, cancellationToken: TestContext.Current.CancellationToken);
}
