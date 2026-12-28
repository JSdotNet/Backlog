using System.ComponentModel;
using System.Text.RegularExpressions;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>import_plan</c>: an agent brings in a plan, or a later version of one, through the Import
/// dialog's <see cref="ImportPlan"/> with <see cref="ImportPlan.UnstartedSteps.UpdateInPlace"/>.
/// A refusal is an <see cref="ModelContextProtocol.McpException"/>, and nothing was written.
/// </summary>
/// <remarks>Decision: local ADR 0096 §2
/// Rule: .devbook/domain/work/features.task.md#re-importing-an-updated-plan</remarks>
public static partial class ImportPlanForAgent
{
    /// <param name="RawText">The whole plan document.</param>
    /// <param name="Repository">The repository of each task entry that names none, or null.</param>
    [OutsideUnitOfWork("Brings the plan in through the ImportPlan handler, whose command runs in its own unit of work.")]
    public sealed record Command(string RawText, string? Repository = null);

    /// <summary>What the import did, by outcome.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-names-what-it-did</remarks>
    /// <param name="Skipped">The settled entries the plan lists, left alone, each with the status it has.</param>
    /// <param name="Roadmap">The roadmap half, or null when there is nothing to say about it.</param>
    /// <param name="UnresolvedDependencies">Task <c>after:</c> values that named a <c>plan</c> entry, left out.</param>
    /// <param name="ArchivedRepositories">The archived repositories entries were filed under, as <c>owner/name</c>.</param>
    public sealed record Response(
        Outcome Created,
        Outcome Updated,
        Outcome Archived,
        Outcome Skipped,
        RoadmapOutcome? Roadmap,
        IReadOnlyList<UnresolvedDependency> UnresolvedDependencies,
        IReadOnlyList<string> ArchivedRepositories);

    /// <summary>The entries one outcome befell, counted.</summary>
    public sealed record Outcome(int Count, IReadOnlyList<EntryRefPayload> Entries);

    /// <summary>An <c>after:</c> value left out, and the entry that wrote it: its <c>id:</c>, tag or title.</summary>
    public sealed record UnresolvedDependency(string Entry, string After);

    /// <summary>What the import did to the roadmap.</summary>
    /// <param name="Relengthened">Items whose end moved with the effort of their tasks.</param>
    /// <param name="Skipped">Titles of <c>plan</c> entries without exactly one plan tag.</param>
    /// <param name="EffortIgnored">Titles of <c>plan</c> entries whose <c>effort:</c> was not used.</param>
    /// <param name="AmbiguousTags">Tags several items carry; the oldest item was updated.</param>
    /// <param name="Refusal">Why the roadmap took nothing, or null. The tasks are imported either way.</param>
    public sealed record RoadmapOutcome(
        int Created,
        int Updated,
        int Relengthened,
        IReadOnlyList<string> Skipped,
        IReadOnlyList<string> EffortIgnored,
        IReadOnlyList<string> AmbiguousTags,
        IReadOnlyList<UnresolvedDependency> UnresolvedDependencies,
        string? Refusal);

    /// <summary>An entry whose heading holds no title. The parser drops it, so its step would read as one the plan left out.</summary>
    private static Error UntitledEntry(string entry) => Error.Validation(
        "import.untitled_entry",
        $"{entry} has no title after its `#`. Nothing was imported. Write the title and send the whole plan again.");

    /// <summary>A code block that never closes. The parser reads every later step as part of it.</summary>
    private static Error UnclosedCodeFence(string title) => Error.Validation(
        "import.unclosed_code_fence",
        $"A code block in the entry '{title}' is not closed, so the steps after it would be read as its text. Nothing was imported. A code block must open and close on lines that start with ```, not behind a list marker or other text. Correct it and send the whole plan again.");

    /// <summary>A line holding a <c>#</c> alone, which an editor that trims lines leaves of an untitled heading.</summary>
    [GeneratedRegex(@"^[ \t]*#[ \t]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LoneHashLine { get; }

    /// <param name="import">The Import dialog's use case.</param>
    /// <param name="repositories">Resolves a name to a known repository; never registers one (local ADR 0093 §4).</param>
    public sealed class Handler(
        ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>> import,
        IRepositoryDirectory repositories) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var text = command.RawText ?? string.Empty;

            // Every refusal here comes before the import, which registers a name it does not know.
            RequireWhole(text);
            foreach (var segment in EntryTextParser.SplitSegments(text)) RequireReadable(segment);
            var scope = string.IsNullOrWhiteSpace(command.Repository)
                ? null
                : RepositoryScope.Resolve(repositories, command.Repository).ValueOrThrow();

            var imported = await import
                .Handle(new ImportPlan.Command(text, scope?.Id, Unstarted: ImportPlan.UnstartedSteps.UpdateInPlace), cancellationToken)
                .ConfigureAwait(false);

            return Answer(imported.ValueOrThrow());
        }

        /// <summary>Refuses text whose steps the parser would run together or leave out, since the import
        /// would archive them as dropped.</summary>
        private static void RequireWhole(string text)
        {
            // `# ` opens an entry for the parser where a lone `#` does not, so both read as one here.
            var segments = EntryTextParser.SplitSegments(LoneHashLine.Replace(text.ReplaceLineEndings("\n"), "# "));

            for (var i = 0; i < segments.Count; i++)
            {
                var parsed = EntryTextParser.Parse(segments[i]);
                if (!string.IsNullOrWhiteSpace(parsed.Title) || segments[i].Trim() is "" or "#") continue;

                var entry = $"Entry {i + 1} of the document";
                throw McpFailure.From(UntitledEntry(parsed.ImportItemId is { } id ? $"{entry}, `id:{id}`," : entry));
            }

            // The parser's own fence rule answers it: a heading added at the end opens an entry unless a block is open.
            if (EntryTextParser.SplitSegments($"{text}\n# End").Count == EntryTextParser.SplitSegments(text).Count && !string.IsNullOrWhiteSpace(text))
            {
                throw McpFailure.From(UnclosedCodeFence(EntryTextParser.Parse(segments[^1]).Title.Trim()));
            }
        }

        private void RequireReadable(string segment)
        {
            var parsed = EntryTextParser.Parse(segment);

            if (EntryTextParser.BareMetadataLine(segment) is { } rewrite)
            {
                throw McpFailure.From(Error.Validation(
                    TaskEntryErrorCodes.MetadataLineNotBackticked,
                    $"The line after the title of '{parsed.Title.Trim()}' is a metadata line written without backticks, so it "
                    + "would be saved as prose. Nothing was imported. Wrap every token in its own backticks and send the "
                    + $"whole plan again: {rewrite}"));
            }

            // A plan entry's repository is held as written, known or not (local ADR 0096 §4).
            if (parsed.Kind == EntryKind.Plan) return;

            foreach (var name in parsed.RepoIds ?? []) RepositoryScope.Resolve(repositories, name).ValueOrThrow();
        }

        private static Response Answer(ImportPlan.Response imported)
        {
            var updated = (imported.UpdatedEntries ?? []).Select(entry => entry.Id).ToHashSet();

            return new Response(
                Of(imported.Entries.Where(entry => !updated.Contains(entry.Id))),
                Of(imported.UpdatedEntries),
                Of(imported.ArchivedEntries),
                Of(imported.SkippedEntries),
                imported.Roadmap is { } roadmap
                    ? new RoadmapOutcome(
                        roadmap.Created,
                        roadmap.Updated,
                        roadmap.Relengthened,
                        roadmap.Skipped,
                        roadmap.EffortIgnored,
                        roadmap.AmbiguousTags,
                        Unresolved(roadmap.UnresolvedDependencies),
                        roadmap.Refusal)
                    : null,
                Unresolved(imported.UnresolvedTaskDependencies),
                imported.ArchivedRepositories ?? []);
        }

        private static Outcome Of(IEnumerable<TaskView>? entries)
        {
            List<EntryRefPayload> references = [.. (entries ?? []).Select(ToolSupport.Reference)];
            return new Outcome(references.Count, references);
        }

        private static List<UnresolvedDependency> Unresolved(IEnumerable<ImportUnresolvedDependencyDto>? values) =>
            [.. (values ?? []).Select(value => new UnresolvedDependency(value.Entry, value.After))];
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "import_plan";

        [McpServerTool(Name = Name, Title = "Import or update a plan", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Brings a whole plan document into the backlog, or updates a plan already there. Always send the whole plan: "
            + "a draft or ready step of the plan that the document leaves out is archived. To add one step, add it to "
            + "the document. Every step needs `id:<slug>` and exactly one plan tag `+plan`, each in its own backticks on the "
            + "metadata line; a step already held is matched on the two and updated in place, keeping its entry id. A "
            + "status the document states is applied, to a step in progress too, so leave the status out to keep the one "
            + "an entry has. A done, archived or ticked step is skipped, never revived, and listed with its status. A "
            + "`plan` entry adds or updates the roadmap item with its tag. An unknown repository, a missing title, `id:` "
            + "or plan tag, a metadata line without backticks, an unclosed code block, or a step the backlog already "
            + "holds from elsewhere or under another plan refuses the whole call and writes nothing. Sending the same document again changes "
            + "nothing until a step has started: a stated `!ready` then moves that step back to ready.")]
        public Task<Response> ImportPlanAsync(
            [Description(
                "The whole plan as markdown: per entry a `# Title` line, a metadata line whose tokens are each in "
                + "backticks, e.g. `prompt` `+plan` `id:<slug>` `after:<slug>` `effort:3`, then the body.")]
            string rawText,
            [Description(
                "Optional. The repository in owner/name form for each step that names no `repo:` of its own. It must be "
                + "one Backlog knows; none is registered.")]
            string? repository = null,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(rawText, repository), cancellationToken);
    }
}
