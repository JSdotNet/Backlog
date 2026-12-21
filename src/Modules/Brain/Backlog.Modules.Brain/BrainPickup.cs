using System.Text;

using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Answers <see cref="IBrainPickup"/>: a Brain note made into backlog work, over Work's
/// Work's task handlers and the Brain's <see cref="IBrainNoteLinkWriter"/>.</summary>
/// <remarks>Here because only an adapter may see the Brain, Tasks and the Inbox at once;
/// a refused link never undoes the work (<c>.devbook/domain/brain/requirements.md#requirement-a-refused-link-keeps-the-work</c>); the task's <c>#brain:</c> reference: local ADR 0092 §13.</remarks>
public sealed class BrainPickup : IBrainPickup
{
    /// <summary>What Create task answers while no Brain folder is set.</summary>
    public const string NoBrain = "Set up your Brain in Settings › Storage first.";

    /// <summary>What Create task answers in a host that composes no backlog.</summary>
    public const string NoBacklog = "The backlog is not available here.";

    private readonly IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>? _list;
    private readonly IQueryHandler<GetTask.Query, TaskView?>? _get;
    private readonly ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>? _save;
    private readonly ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>? _setReferences;
    private readonly IBrainFolderSource _brain;
    private readonly IBrainNoteLinkWriter _links;
    private readonly IRepositoryDirectory? _repositories;

    public BrainPickup(
        IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>? list,
        IQueryHandler<GetTask.Query, TaskView?>? get,
        ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>? save,
        ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>? setReferences,
        IBrainFolderSource brain,
        IBrainNoteLinkWriter links,
        IRepositoryDirectory? repositories = null)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(links);

        _list = list;
        _get = get;
        _save = save;
        _setReferences = setReferences;
        _brain = brain;
        _links = links;
        _repositories = repositories;
    }

    /// <summary>What a pickup answers when the note's <c>repos</c> names a
    /// repository this workspace does not have, after the name.</summary>
    public const string UnknownRepository = "is not a repository this workspace has. Fix the note's repos field, or add the repository in Settings.";

    /// <summary>
    /// The note's <c>repos</c> as the registry's ids, or the first one it does not
    /// know. Asked read-only, as a batch route asks: the field is free text, and a
    /// typo must not become a repository the import registers.
    /// </summary>
    private (IReadOnlyList<string> Ids, string? Unknown) ResolveRepos(IReadOnlyList<string> repos)
    {
        var ids = new List<string>(repos.Count);
        foreach (var repo in repos)
        {
            if (_repositories?.Resolve(repo) is not { } known) return ([], repo);
            if (!ids.Contains(known.Id, StringComparer.OrdinalIgnoreCase)) ids.Add(known.Id);
        }

        return (ids, null);
    }

    public string? CreateTaskUnavailableReason =>
        _brain.BrainRoot is null ? NoBrain
        : _list is null || _save is null || _setReferences is null ? NoBacklog
        : null;

    public Task<BrainPickupResult> CreateTaskAsync(string notePath, string? line = null, CancellationToken cancellationToken = default) =>
        CreateAsync(notePath, [line], life: null, cancellationToken);

    public Task<BrainPickupResult> CreateTasksAsync(string notePath, IReadOnlyList<string> lines, string? life, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Count == 0
            ? Task.FromResult(BrainPickupResult.Failed("No action line is ticked, so no task was created."))
            : CreateAsync(notePath, [.. lines], BrainLife.Parse(life), cancellationToken);
    }

    /// <summary>One draft task per line — the note's title for a null line — in
    /// each repository the note names, each pointing back at the note, then every
    /// id appended to its <c>tasks</c>.</summary>
    private async Task<BrainPickupResult> CreateAsync(string notePath, IReadOnlyList<string?> lines, string? life, CancellationToken cancellationToken)
    {
        if (CreateTaskUnavailableReason is { } unavailable) return BrainPickupResult.Failed(unavailable);
        var list = _list!;
        var save = _save!;
        var setReferences = _setReferences!;

        if (await ReadNoteAsync(notePath, cancellationToken).ConfigureAwait(false) is not { } note)
        {
            return BrainPickupResult.Failed(BrainRefusals.NotANote);
        }

        var (repos, unknownRepo) = ResolveRepos(note.Repos);
        if (unknownRepo is not null) return BrainPickupResult.Failed($"The task was not created: `{unknownRepo}` {UnknownRepository}");

        var reference = BrainNoteAddress.Format(note.Path);
        IReadOnlyList<string?> repoTargets = repos.Count == 0 ? [null] : [.. repos];
        var targets = lines
            .SelectMany(line => repoTargets.Select(repo => (Title: BrainPickupText.TitleFromLine(line) ?? note.Title, Repo: repo)))
            .ToList();

        // Appended after everything the person has ranked, as a routed item is.
        var order = (await list.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false)).Count;
        var created = new List<Guid>(targets.Count);

        foreach (var (title, repo) in targets)
        {
            var saved = await save.Handle(new SaveTaskFromText.Command(null, TaskText(title, repo, life), order++), cancellationToken).ConfigureAwait(false);
            var stopped = saved switch
            {
                Ok<SaveTaskFromText.Response>(var savedTask) => await ReferAsync(savedTask.Entry.Id).ConfigureAwait(false),
                Failure { Error: var refused } => created.Count == 0
                    ? BrainPickupResult.Failed($"The task was not created: {refused.Message}")
                    : await LinkTasksAsync(note.Path, created, $"Only {created.Count} of {targets.Count} tasks were created: {refused.Message}", cancellationToken).ConfigureAwait(false),
                _ => BrainPickupResult.Failed("The task was not created: the backlog gave no answer."),
            };
            if (stopped is not null) return stopped;
        }

        return await LinkTasksAsync(note.Path, created, null, cancellationToken).ConfigureAwait(false);

        // Null when the task was made and points back at the note, so the loop goes on.
        async Task<BrainPickupResult?> ReferAsync(Guid id)
        {
            created.Add(id);

            var referenced = await setReferences.Handle(new SetDevbookReferences.Command(id, [reference]), cancellationToken).ConfigureAwait(false);
            if (referenced is Failure { Error: var firstError })
            {
                return await LinkTasksAsync(note.Path, created, $"The task does not point back at the note: {firstError.Message}", cancellationToken).ConfigureAwait(false);
            }

            return null;
        }
    }

    public async Task<int> RepointTasksAsync(IReadOnlyList<string> taskIds, string fromPath, string toPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(fromPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(toPath);
        if (_get is not { } get || _setReferences is not { } setReferences) return 0;

        var from = fromPath.Replace('\\', '/');
        var repointed = 0;
        foreach (var raw in taskIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(raw.Trim(), out var id) || await get.Handle(new GetTask.Query(id), cancellationToken).ConfigureAwait(false) is not { } task) continue;

            var moved = false;
            var references = task.DevbookReferences
                .Select(reference =>
                {
                    if (!BrainNoteAddress.TryParse(reference, out var address)
                        || !string.Equals(address.Path, from, StringComparison.OrdinalIgnoreCase))
                    {
                        return reference;
                    }

                    moved = true;
                    return BrainNoteAddress.Format(toPath, address.Slug);
                })
                .ToList();
            if (!moved) continue;

            if (await setReferences.Handle(new SetDevbookReferences.Command(id, references), cancellationToken).ConfigureAwait(false) is not Failure) repointed++;
        }

        return repointed;
    }

    /// <summary>Appends every task made to the note's <c>tasks</c>, stopping at the
    /// first refusal: the writer refuses a block for good, so the rest would be too.</summary>
    private async Task<BrainPickupResult> LinkTasksAsync(string notePath, List<Guid> created, string? shortfall, CancellationToken cancellationToken)
    {
        var made = created.Count == 1 ? "Task created" : $"{created.Count} tasks created";
        var tail = shortfall is null ? string.Empty : $" {shortfall}";

        foreach (var id in created)
        {
            var link = await _links.AppendTaskAsync(notePath, id.ToString("D"), cancellationToken).ConfigureAwait(false);
            if (!link.Succeeded)
            {
                return new BrainPickupResult(BrainPickupOutcome.NotLinked, created, $"{made}. The link was not written into the note: {link.Error}{tail}");
            }
        }

        return new BrainPickupResult(
            shortfall is null ? BrainPickupOutcome.Linked : BrainPickupOutcome.NotLinked,
            created,
            $"{made}, and the note lists {(created.Count == 1 ? "it" : "them")}.{tail}");
    }

    /// <summary>A draft task's entry text: the title on its line, then its type,
    /// <c>!draft</c>, the note's life as a tag when it has one and, for a
    /// repository, its <c>repo:</c>.</summary>
    internal static string TaskText(string title, string? repo, string? life = null)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(TitleLine(title)).Append('\n');
        text.Append("`task` `!draft`");
        if (BrainLife.Parse(life) is { } tag) text.Append(" `#").Append(tag).Append('`');
        if (!string.IsNullOrWhiteSpace(repo)) text.Append(" `repo:").Append(repo.Trim()).Append('`');
        return text.Append('\n').ToString();
    }

    /// <summary>A title as one line no token can start in: whitespace runs made one
    /// space, and a backtick, which would open a token, dropped.</summary>
    private static string TitleLine(string title) =>
        string.Join(' ', title.Replace('`', '\'').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The note's text and what a pickup reads off it, or null for a path
    /// that leaves the Brain, is not a <c>.md</c> file, or is not there.</summary>
    private async Task<BrainPickupNote?> ReadNoteAsync(string notePath, CancellationToken cancellationToken)
    {
        if (_brain.BrainRoot is not { } root || string.IsNullOrWhiteSpace(notePath)) return null;

        var relative = notePath.Replace('\\', '/').Trim().TrimStart('/');
        if (!relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        // One plain name per segment, as the link writer takes a path: no empty,
        // dot or dot-dot segment, so the path the task references is the
        // one the writer and the Brain address read.
        if (relative.Split('/').Any(segment => segment.Length == 0 || segment.StartsWith('.'))) return null;

        var rootFull = Path.GetFullPath(root);
        var full = Path.GetFullPath(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        var inside = rootFull.EndsWith(Path.DirectorySeparatorChar) ? rootFull : rootFull + Path.DirectorySeparatorChar;
        if (!full.StartsWith(inside, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;

        string text;
        try
        {
            text = await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return new BrainPickupNote(
            relative,
            TitleOf(text) ?? Path.GetFileNameWithoutExtension(full),
            text,
            [.. BrainNoteLinks.ReadList(text, "repos").Select(repo => repo.Trim()).Where(repo => repo.Length > 0 && !repo.Any(char.IsWhiteSpace)).Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>The note's first level-1 heading outside a fence.</summary>
    private static string? TitleOf(string text)
    {
        var fenced = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (!fenced && line.StartsWith("# ", StringComparison.Ordinal) && line[2..].Trim() is { Length: > 0 } title) return title;
        }

        return null;
    }
}

/// <summary>A note as a pickup reads it.</summary>
/// <param name="Path">Relative to the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its first level-1 heading, else its file name.</param>
/// <param name="Text">The whole file.</param>
/// <param name="Repos">Its <c>repos</c> field's values.</param>
internal sealed record BrainPickupNote(string Path, string Title, string Text, IReadOnlyList<string> Repos);
