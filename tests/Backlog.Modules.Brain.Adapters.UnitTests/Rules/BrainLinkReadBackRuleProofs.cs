using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;
using JSdotNet.Domain.Testing;
using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Brain.Adapters.UnitTests.Rules;

/// <summary>
/// The proof of <c>brain.cross-linking.link-is-read-back-in-either-list-style</c>
/// (<c>.devbook/domain/brain/domain.invariants.md#cross-linking</c>, local ADR 0079), through
/// the Brain's own database: Devbook's builder reads a note under
/// <see cref="BrainCorpusProfile"/>, whose <see cref="BrainCorpusProfile.BlockListFields"/>
/// the rule fills. It builds a database, so it runs beside the suites that do.
/// </summary>
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainLinkReadBackRuleProofs : IDisposable
{
    private const string Flow = "0c8a1b4e-2f6d-4a37-9c11-5e0b7d3f2a90";
    private const string Block = "7b908425-4208-497e-a978-d3c5b3faa597";

    private readonly TemporaryDirectory _temp = new("backlog-brain-rule-read-back");

    private string Brain => _temp.Combine("Brain");

    [ProofFact("brain.cross-linking.link-is-read-back-in-either-list-style")]
    public void A_block_list_names_its_tasks_in_the_database_as_a_flow_list_does()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n- `projects`\n");
        Write("projects/flow.md", $"# Flow\n\n```meta\ntype: note\ntasks: [{Flow}]\n```\n");
        Write("projects/block.md", $"# Block\n\n```meta\ntype: note\ntasks:\n  - {Block}\n```\n");
        var target = DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), Brain)!;

        Assert.True(DevbookDatabaseBuilder.Build(Brain, target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));

        using var database = DevbookDatabase.TryOpen(target);
        Assert.NotNull(database);
        Assert.Equal([Flow], BrainTaskLinkReader.TasksOf(database, "projects/flow.md").Select(link => link.TaskId));
        Assert.Equal([Block], BrainTaskLinkReader.TasksOf(database, "projects/block.md").Select(link => link.TaskId));
    }

    private void Write(string relativePath, string text)
    {
        var path = Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
