namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// Roadmap's view of the Brain's projects and archive areas (local ADR 0092 §12): which
/// note is a project note it can offer to archive, and the move, which keeps the
/// file's bytes.
/// </summary>
public sealed class BrainRoadmapProjectNotesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-project-notes-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainRoadmapProjectNotes Notes()
    {
        var source = new BrainFolderSource(() => _temp.Path);
        return new BrainRoadmapProjectNotes(source, new BrainNoteLinkWriter(source));
    }

    private string Note(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Theory]
    [InlineData("projects/house.md", true)]
    [InlineData("Projects/client/house.md", true)]
    [InlineData("areas/house.md", false)]
    [InlineData("archive/house.md", false)]
    [InlineData("projects.md", false)]
    [InlineData("", false)]
    public void Only_a_note_in_the_projects_area_can_be_archived(string notePath, bool expected)
    {
        Assert.Equal(expected, Notes().CanArchive(notePath));
    }

    [Fact]
    public void A_Brain_with_no_archive_area_is_never_offered_the_move()
    {
        File.WriteAllText(_temp.Combine("CONVENTIONS.md"), "## Areas\n\n| Area | Folder |\n|---|---|\n| Projects | projects |\n| Areas | areas |\n");

        Assert.False(Notes().CanArchive("projects/house.md"));
    }

    [Fact]
    public void The_projects_area_is_the_one_the_conventions_name()
    {
        File.WriteAllText(_temp.Combine("CONVENTIONS.md"), "## Areas\n\n| Area | Folder |\n|---|---|\n| Projects | work |\n| Archive | done |\n");

        var notes = Notes();

        Assert.True(notes.CanArchive("work/house.md"));
        Assert.False(notes.CanArchive("projects/house.md"));
    }

    [Fact]
    public async Task The_move_answers_the_new_path_and_keeps_the_bytes()
    {
        var source = Note("projects/house.md", "# House\r\n\r\n```meta\r\nroadmap: [house]\r\n```\r\n\r\nBody.\n");
        var before = await File.ReadAllBytesAsync(source, Ct);

        var move = await Notes().ArchiveAsync("projects/house.md", Ct);

        Assert.True(move.Moved);
        Assert.Equal("archive/house.md", move.NewPath);
        Assert.False(File.Exists(source));
        Assert.Equal(before, await File.ReadAllBytesAsync(_temp.Combine("archive", "house.md"), Ct));
    }

    [Fact]
    public async Task A_refused_move_answers_why_and_moves_nothing()
    {
        Note("projects/house.md", "# House\n");
        Note("archive/house.md", "# Older house\n");

        var move = await Notes().ArchiveAsync("projects/house.md", Ct);

        Assert.False(move.Moved);
        Assert.Contains("taken", move.Error, StringComparison.Ordinal);
        Assert.True(File.Exists(_temp.Combine("projects", "house.md")));
    }
}
