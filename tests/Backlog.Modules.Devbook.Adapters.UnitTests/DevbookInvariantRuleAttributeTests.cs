using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;
namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// An invariant's <c>rule</c> (devbook contract 41) — the id of the code rule
/// that enforces it, shared by the chapter, the rule in code and its proving test
/// (local ADR 0079 §6) — as one <c>node_attribute</c> row named <c>rule</c>, read
/// back through <see cref="DevbookDatabase.Attributes(string)"/>.
/// <see cref="DevbookBuilderParityTests"/> holds the Node writer to the same rows.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookInvariantRuleAttributeTests : IDisposable
{
    private const string ChapterPath = ".devbook/domain/work/domain.task.invariants.md";

    private const string Markdown = """
        # Task invariants

        ```meta
        type: invariants
        ```

        ## Invariant: A task moves only along its lifecycle

        ```meta
        type: invariant
        tests: unit:dotnet:Work.Tests.TaskTests.Status_lifecycle
        rule: work.task.status-lifecycle
        ```

        ## Invariant: A task has a title

        ```meta
        type: invariant
        ```
        """;

    private DevbookDatabase? _opened;

    private readonly TemporaryDirectory _temp = new("backlog-invariant-rule");

    [Fact]
    public void An_invariant_s_rule_is_a_rule_attribute_of_its_chapter()
    {
        var rules = Build().Attributes("rule");

        Assert.Equal(["work.task.status-lifecycle"], rules[$"{ChapterPath}#invariant-a-task-moves-only-along-its-lifecycle"]);
    }

    [Fact]
    public void An_invariant_without_a_rule_has_no_rule_attribute()
    {
        var rules = Build().Attributes("rule");

        Assert.False(rules.Contains($"{ChapterPath}#invariant-a-task-has-a-title"));
        Assert.Equal(1, rules.Count);
    }

    private DevbookDatabase Build()
    {
        var file = _temp.Combine(ChapterPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, Markdown);
        var target = _temp.Combine("out", "devbook.db");

        Assert.True(DevbookDatabaseBuilder.Build(_temp.Path, target, TestContext.Current.CancellationToken));

        var database = DevbookDatabase.TryOpen(target);
        Assert.NotNull(database);
        _opened = database;
        return database;
    }

    public void Dispose()
    {
        _opened?.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
