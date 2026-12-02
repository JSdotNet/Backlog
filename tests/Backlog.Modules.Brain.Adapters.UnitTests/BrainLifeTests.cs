using Microsoft.Data.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// A Brain note's life (local ADR 0076 §1, <c>.devbook/domain/brain/features.md#life-lens</c>):
/// its <c>life</c> field, else a <c>work</c> or <c>personal</c> folder in its path,
/// the field winning — derived, built into the Brain's own database on the file's
/// node, and read back by path for the lens; and what each lens lets through.
/// </summary>
// Beside the other suites that build and open Brain databases: clearing the Sqlite
// pools on dispose is process-wide, so these do not run alongside them.
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainLifeTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-life");

    private string Brain => _temp.Combine("Brain");

    [Theory]
    [InlineData("work", "projects/plan.md", "work")]
    [InlineData(" Personal ", "projects/plan.md", "personal")]
    [InlineData("personal", "Work/projects/plan.md", "personal")]
    [InlineData(null, "Work/projects/plan.md", "work")]
    [InlineData(null, "areas/PERSONAL/garden.md", "personal")]
    [InlineData(null, "areas/work\\team.md", "work")]
    [InlineData("hobby", "Work/plan.md", "work")]
    [InlineData(null, "areas/work.md", null)]
    [InlineData(null, "areas/workshop/plan.md", null)]
    [InlineData(null, "projects/plan.md", null)]
    [InlineData(null, null, null)]
    public void The_field_wins_else_the_first_life_folder_decides(string? field, string? path, string? life) =>
        Assert.Equal(life, BrainLife.Of(field, path));

    [Theory]
    [InlineData(null, "Werk/plan.md", "work")]
    [InlineData(null, "werk/projects/launch.md", "work")]
    [InlineData(null, "Werk/personal/aside.md", "work")]
    [InlineData("personal", "Werk/plan.md", "personal")]
    [InlineData(null, "Thuis\\garden.md", "personal")]
    [InlineData(null, "projects/Werk/plan.md", null)]
    [InlineData(null, "Werk.md", null)]
    [InlineData(null, "Work/plan.md", "work")]
    public void A_lens_folder_gives_its_notes_its_life_whatever_its_name(string? field, string? path, string? life) =>
        Assert.Equal(life, BrainLife.Of(field, path, [new BrainLensFolder("Werk", "work"), new BrainLensFolder("Thuis", "personal")]));

    [Fact]
    public void A_lens_folder_by_another_name_is_built_and_read_back_with_its_life()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Lens\n\n| Folder | Life |\n|---|---|\n| Werk | work |\n| `Thuis` | Personal |\n");
        Write("Werk/projects/launch.md", "# Launch\n");
        Write("Werk/home.md", "# Home\n\n```meta\nlife: personal\n```\n");
        Write("Thuis/garden.md", "# Garden\n");
        Write("projects/loose.md", "# Loose\n");
        var target = DatabaseFor(Brain)!;
        Assert.True(DevbookDatabaseBuilder.Build(Brain, target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));

        using (var database = DevbookDatabase.TryOpen(target))
        {
            Assert.NotNull(database);
            Assert.Equal(
                new Dictionary<string, string>
                {
                    ["Thuis/garden.md"] = "personal",
                    ["Werk/home.md"] = "personal",
                    ["Werk/projects/launch.md"] = "work",
                },
                database.Lives());
        }

        // Written since the build: its lens folder still answers.
        using var reader = new BrainLifeReader(() => Brain, DatabaseFor);
        Assert.Equal("work", reader.LifeOf("Werk/new.md"));
        Assert.Null(reader.LifeOf("projects/loose.md"));
    }

    [Theory]
    [InlineData(BrainLifeLens.All, null, true)]
    [InlineData(BrainLifeLens.All, "work", true)]
    [InlineData(BrainLifeLens.Work, "work", true)]
    [InlineData(BrainLifeLens.Work, "personal", false)]
    [InlineData(BrainLifeLens.Work, null, false)]
    [InlineData(BrainLifeLens.Personal, "personal", true)]
    [InlineData(BrainLifeLens.Personal, null, false)]
    public void A_note_with_no_life_shows_under_all_only(BrainLifeLens lens, string? life, bool shown) =>
        Assert.Equal(shown, lens.Shows(life));

    [Theory]
    [InlineData("work", BrainLifeLens.Work)]
    [InlineData("personal", BrainLifeLens.Personal)]
    [InlineData(null, BrainLifeLens.All)]
    [InlineData("later", BrainLifeLens.All)]
    public void A_stored_lens_reads_back_and_anything_else_is_all(string? stored, BrainLifeLens lens) =>
        Assert.Equal(lens, BrainLifeLenses.Parse(stored));

    [Fact]
    public void The_database_carries_each_notes_life_and_the_reader_answers_it_by_path()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder |\n|---|---|\n| Areas | areas |\n| Projects | projects |\n");
        Write("areas/work/team.md", "# Team\n");
        Write("areas/work/home.md", "# Home\n\n```meta\nlife: personal\n```\n");
        Write("projects/launch.md", "# Launch\n\n```meta\nlife: work\n```\n\n## Aside\n\n```meta\nlife: personal\n```\n");
        Write("projects/loose.md", "# Loose\n");
        var target = DatabaseFor(Brain)!;
        Assert.True(DevbookDatabaseBuilder.Build(Brain, target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));

        using (var database = DevbookDatabase.TryOpen(target))
        {
            Assert.NotNull(database);
            Assert.Equal(
                new Dictionary<string, string>
                {
                    ["areas/work/home.md"] = "personal",
                    ["areas/work/team.md"] = "work",
                    ["projects/launch.md"] = "work",
                },
                database.Lives());
        }

        using var reader = new BrainLifeReader(() => Brain, DatabaseFor);
        Assert.Equal("personal", reader.LifeOf("areas/work/home.md"));
        Assert.Equal("work", reader.LifeOf("projects\\launch.md"));
        Assert.Null(reader.LifeOf("projects/loose.md"));

        // Written since the build: its folders still answer.
        Assert.Equal("personal", reader.LifeOf("projects/personal/new.md"));
    }

    [Fact]
    public void No_brain_or_a_broken_database_falls_back_to_the_folders()
    {
        var brokenPath = _temp.Combine("broken.db");
        File.WriteAllText(brokenPath, "this is not a database");

        using var none = new BrainLifeReader(() => null, DatabaseFor);
        using var broken = new BrainLifeReader(() => Brain, _ => brokenPath);

        Assert.Equal("work", none.LifeOf("work/plan.md"));
        Assert.Null(broken.LifeOf("projects/plan.md"));
        Assert.Equal("personal", broken.LifeOf("Personal/plan.md"));
    }

    private string? DatabaseFor(string root) =>
        DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), root);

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
