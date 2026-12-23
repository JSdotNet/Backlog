using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Work.Contracts.Plans.Services;

namespace Backlog.Modules.Brain;

/// <summary>Answers Work's <see cref="IRoadmapProjectNotes"/> over the Brain folder (local ADR 0092 §12): the areas the conventions declare, and the move
/// <see cref="IBrainNoteLinkWriter.ArchiveAsync"/> makes. A project note's first segment is the projects area's folder (the area named Projects, or
/// <c>projects</c>), and only while the Brain has an archive area; a Brain without one is never offered the move.</summary>
public sealed class BrainRoadmapProjectNotes : IRoadmapProjectNotes
{
    private readonly BrainFolderSource _brain;
    private readonly IBrainNoteLinkWriter _writer;

    public BrainRoadmapProjectNotes(BrainFolderSource brain, IBrainNoteLinkWriter writer)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(writer);
        _brain = brain;
        _writer = writer;
    }

    public bool CanArchive(string notePath)
    {
        if (string.IsNullOrWhiteSpace(notePath)) return false;

        var segments = notePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2) return false;

        var areas = _brain.Areas();
        if (!areas.Any(BrainNoteLinkWriter.IsArchive)) return false;

        return areas.Any(area => IsProjects(area) && string.Equals(area.Folder, segments[0], StringComparison.OrdinalIgnoreCase));
    }

    public async Task<RoadmapNoteMove> ArchiveAsync(string notePath, CancellationToken cancellationToken = default)
    {
        var moved = await _writer.ArchiveAsync(notePath, cancellationToken).ConfigureAwait(false);
        return moved.Outcome is BrainLinkOutcome.Moved && moved.RelativePath is { } path
            ? RoadmapNoteMove.To(path)
            : RoadmapNoteMove.Refused(moved.Error ?? $"{notePath} was not moved.");
    }

    private static bool IsProjects(BrainArea area) =>
        string.Equals(area.Name.Trim(), "Projects", StringComparison.OrdinalIgnoreCase)
        || string.Equals(area.Folder, "projects", StringComparison.OrdinalIgnoreCase);
}
