using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// The Brain setup popover's port over the folder (<see cref="IBrainSetup"/>): the
/// templates in <see cref="BrainConventionTemplate.NoteTemplatesFolder"/>, read for
/// their heading and <c>type</c>, and the convention as <see cref="BrainConventions"/>
/// reads it. The one write is <see cref="BrainFolderSetup.CreateConventions"/>,
/// the Settings card's own.
/// </summary>
public sealed class BrainSetupReader(IBrainFolderSource brain, BrainFolderSetup setup) : IBrainSetup
{
    private readonly IBrainFolderSource _brain = brain ?? throw new ArgumentNullException(nameof(brain));
    private readonly BrainFolderSetup _setup = setup ?? throw new ArgumentNullException(nameof(setup));

    public Task<BrainSetupSummary> ReadAsync(CancellationToken cancellationToken = default) =>
        _brain.BrainRoot is { } root
            ? Task.Run(() => Read(root), cancellationToken)
            : Task.FromResult(BrainSetupSummary.None);

    public Task<string?> CreateConventionsAsync(CancellationToken cancellationToken = default) =>
        _brain.BrainRoot is { } root
            ? Task.Run(() => _setup.CreateConventions(root).Error, cancellationToken)
            : Task.FromResult<string?>("No Brain folder is set.");

    private static BrainSetupSummary Read(string root)
    {
        var markdown = ReadText(Path.Combine(root, BrainConventions.FileName));

        // The collections the tabs show; the defaults are handed back as the one list.
        var collections = BrainConventions.LayoutCollections(markdown);

        return new BrainSetupSummary(
            ReadTemplates(root, collections),
            markdown is not null,
            collections,
            ReferenceEquals(collections, BrainConventions.DefaultCollections),
            BrainConventions.IgnoredOrDefault(markdown));
    }

    private static IReadOnlyList<BrainNoteTemplate> ReadTemplates(string root, IReadOnlyList<BrainCollection> collections)
    {
        var folder = Path.Combine(root, BrainConventionTemplate.NoteTemplatesFolder);
        string[] files;
        try
        {
            files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.md", SearchOption.TopDirectoryOnly) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return
        [
            .. files
                .Where(file => string.Equals(Path.GetExtension(file), ".md", StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
                .Select(file => Template(file, ReadText(file) ?? string.Empty, collections))
        ];
    }

    private static BrainNoteTemplate Template(string file, string text, IReadOnlyList<BrainCollection> collections)
    {
        var fileName = Path.GetFileName(file);
        var type = TypeOf(text);
        var usedBy = type is null ? null : collections.FirstOrDefault(collection => BrainConventions.HasType(type, collection.Type))?.Name;

        return new BrainNoteTemplate(
            HeadingOf(text) ?? Path.GetFileNameWithoutExtension(fileName),
            fileName,
            BrainConventionTemplate.NoteTemplatesFolder + "/" + fileName,
            usedBy);
    }

    /// <summary>The template's <c>type</c>: its <c>meta</c> block's, else its YAML
    /// front matter's — a template is the person's file, written either way.</summary>
    private static string? TypeOf(string text)
    {
        if (BrainNoteLinks.ReadFields(text).TryGetValue("type", out var type) && type.Length > 0) return type;

        foreach (var line in FrontMatter(text))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && string.Equals(line[..colon].Trim(), "type", StringComparison.Ordinal))
            {
                var value = line[(colon + 1)..].Trim().Trim('"', '\'');
                return value.Length > 0 ? value : null;
            }
        }

        return null;
    }

    /// <summary>The lines between a leading <c>---</c> and the next; none without
    /// both (<see cref="FrontMatterEnd"/>).</summary>
    private static IEnumerable<string> FrontMatter(string text)
    {
        var lines = Lines(text);
        var end = FrontMatterEnd(lines);
        for (var i = 1; i < end; i++) yield return lines[i];
    }

    /// <summary>The index of the <c>---</c> closing the front matter, or 0 when
    /// there is none: a leading <c>---</c> that never closes is no front matter,
    /// only a rule.</summary>
    private static int FrontMatterEnd(string[] lines)
    {
        if (lines.Length == 0 || lines[0].TrimEnd() != "---") return 0;

        var end = Array.FindIndex(lines, 1, line => line.TrimEnd() == "---");
        return end < 0 ? 0 : end;
    }

    /// <summary>The first <c>#</c> heading outside the front matter and any fence,
    /// of backticks or tildes, closed by a run of the same character.</summary>
    private static string? HeadingOf(string text)
    {
        var lines = Lines(text);
        var end = FrontMatterEnd(lines);
        var start = end == 0 ? 0 : end + 1;

        char? fence = null;
        for (var i = start; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var opening = line.TrimStart();
            if (opening.StartsWith("```", StringComparison.Ordinal) || opening.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (fence is null) fence = opening[0];
                else if (fence == opening[0]) fence = null;
                continue;
            }

            if (fence is null && line.StartsWith("# ", StringComparison.Ordinal) && line[2..].Trim() is { Length: > 0 } heading) return heading;
        }

        return null;
    }

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
