using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// The delivery runs a machine can account for, read from what the two dashboard
/// servers leave in the user profile.
/// <para>
/// Two dashboards, one layout. The <c>claude-desktop</c> plugin's orch-dashboard and
/// the <c>delivery-surface-dashboard</c> that succeeded it both keep run state out of
/// the repository — a worktree is thrown away after its pull request, and run files
/// are not something anyone wants in <c>git status</c> — and both key it the same way:
/// </para>
/// <list type="bullet">
/// <item><description><c>&lt;dashboard&gt;/&lt;slug&gt;-&lt;hash&gt;/runs/*.json</c>
/// — one file per run, where the folder is the worktree's leaf plus eight hex
/// characters of a hash of its full path. The hash is one-way, so the path is not
/// recoverable from here; the folder name is the key this reader hands on, and
/// <see cref="DeliveryRunWorktrees"/> derives the same key from a session's folder
/// so the list can put the two together.</description></item>
/// </list>
/// <para>
/// A run file names no session, and this reader does not pretend otherwise: it hands
/// on the worktree key and the times, and which session a run joins is
/// <see cref="SessionRows"/>' decision, made where both readings are in hand.
/// </para>
/// <para>
/// Failure is proportionate to what failed. A corrupt run file — and there is one on
/// the profile this was written against, cut off mid-write — costs that run and
/// nothing else. A folder whose <c>runs</c> cannot be enumerated is named on the
/// unreadable list and the other folders still read. A dashboard root that is not
/// there is the ordinary case for a machine that never installed that plugin and is
/// not reported at all.
/// </para>
/// <para>
/// A file is parsed once per change, not once per read. The pane reads on every open
/// and every refresh, and the folders hold hundreds of run files of which one or two
/// are moving; a run is a function of its file — the dashboard and worktree its path
/// names, its content, and the write time <see cref="DeliveryRun.UpdatedAt"/> falls
/// back to — so a settled file whose length and write time have not moved is answered
/// with what it was answered with last time. The directory walk still runs on every read,
/// which is what finds a new file and loses a deleted one.
/// </para>
/// </summary>
internal sealed partial class DeliveryRunReader
{
    /// <summary>
    /// The folder this product writes its own runs into, and the third the reader
    /// crosses.
    /// <para>
    /// A folder of its own rather than a share of <c>delivery-surface-dashboard</c>,
    /// which is the obvious alternative and the wrong one: that folder belongs to the
    /// dashboard server, which resumes runs out of it and rewrites them on its own
    /// schedule, and two writers in one folder with nothing arbitrating between them
    /// is the failure a single canonical writer exists to prevent. Sharing the
    /// <em>shape</em> is what makes a run recorded here render like an imported one;
    /// sharing the folder would only make the two collide.
    /// </para>
    /// </summary>
    internal const string BacklogDashboard = "backlog";

    /// <summary>The dashboards this reader knows the layout of, by the folder each
    /// keeps under the profile. The plan that asked for this reader named the second
    /// <c>delivery-dashboard</c>; the server that ships writes
    /// <c>delivery-surface-dashboard</c>, and a folder nothing writes is not worth a
    /// read. The third is this product's own — see
    /// <see cref="BacklogDashboard"/>.</summary>
    internal static readonly string[] Dashboards = ["orch-dashboard", "delivery-surface-dashboard", BacklogDashboard];

    /// <summary>
    /// How close to the walk a write time may be and still be trusted on its own — the
    /// Claude session reader's settling window, for the same reason. A write time is
    /// only as fine as the file system keeps it, so a run file read in the tick it was
    /// written can be written again in that tick at the same length: <c>pending</c> and
    /// <c>running</c> are both seven characters, and the ISO stamp beside them is fixed
    /// width. That second write matches on both, and the run it replaced would be
    /// answered until the file next moved — for the last write of a run, for good. A
    /// file written this recently is parsed on every walk and remembered only once it
    /// has settled.
    /// </summary>
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(2);

    private readonly string _home;
    private readonly string _environmentId;
    private readonly string _environment;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Every settled run file as it was parsed, by full path, with the length and write
    /// time it was parsed at. One reader answers its consumer, and the pane can ask
    /// again before its last answer is in, so this is shared and concurrent: two reads
    /// that both miss on one file both parse it, and the second write is the same run.
    /// </summary>
    private readonly ConcurrentDictionary<string, ParsedFile> _parsed = new(StringComparer.Ordinal);

    /// <summary>The profile folder the dashboards write under, normally
    /// <c>~/.claude</c>, named so a test can point the reader at a fixture; the
    /// environment to stamp every run with, an id and a name, for the reason the
    /// session readers take one — a run file found here was written here; and the
    /// clock a write time is judged settled against, the system's unless a test says
    /// otherwise.</summary>
    internal DeliveryRunReader(string home, string environmentId, string environment, TimeProvider? clock = null)
    {
        _home = home;
        _environmentId = environmentId;
        _environment = environment;
        _clock = clock ?? TimeProvider.System;
    }

    internal async Task<DeliveryRunCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        var runs = new List<DeliveryRun>();
        var unreadable = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Once for the walk, before it lists anything: a file is settled when it was
        // last written well before the walk began.
        var settledBefore = _clock.GetUtcNow().UtcDateTime - Settling;

        foreach (var dashboard in Dashboards)
        {
            var root = new DirectoryInfo(Path.Combine(_home, dashboard));

            if (!root.Exists) continue;

            DirectoryInfo[] worktrees;

            try
            {
                worktrees = root.GetDirectories();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                unreadable.Add(dashboard);

                continue;
            }

            foreach (var worktree in worktrees)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await ReadWorktreeAsync(dashboard, worktree, runs, unreadable, seen, settledBefore, cancellationToken).ConfigureAwait(false);
            }
        }

        // Forgotten once the walk no longer finds them: a deleted run is gone from
        // the answer already, and remembering it would only grow the map. A folder
        // that could not be listed this time is forgotten too, and read whole when
        // it can be again.
        foreach (var path in _parsed.Keys)
        {
            if (!seen.Contains(path)) _parsed.TryRemove(path, out _);
        }

        // Folded before anyone sees them: a flow reports to every surface it is bound
        // to, and each surface files the same run under an id of its own, so the
        // folders hold two files for one piece of work. See DeliveryRunMerging.
        return new DeliveryRunCatalog(DeliveryRunMerging.Merge(runs), unreadable);
    }

    private async Task ReadWorktreeAsync(
        string dashboard,
        DirectoryInfo worktree,
        List<DeliveryRun> runs,
        List<string> unreadable,
        HashSet<string> seen,
        DateTime settledBefore,
        CancellationToken cancellationToken)
    {
        var folder = new DirectoryInfo(Path.Combine(worktree.FullName, "runs"));

        if (!folder.Exists) return;

        FileInfo[] files;

        try
        {
            files = folder.GetFiles("*.json");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The worktree's own folder name, not the dashboard's: the surface can
            // then say which worktree's runs are missing rather than blaming the
            // whole dashboard for one folder.
            unreadable.Add($"{dashboard}/{worktree.Name}");

            return;
        }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            seen.Add(file.FullName);

            var run = await ReadRunAsync(dashboard, worktree.Name, file, settledBefore, cancellationToken).ConfigureAwait(false);

            if (run is not null) runs.Add(run);
        }
    }

    /// <summary>
    /// One run file, or null when it is not one. Null rather than a throw for the
    /// reason the live-session reader gives: the file is written by another process,
    /// a half-written one is an ordinary event, and losing one row is the
    /// proportionate answer to it.
    /// <para>
    /// Answered from <see cref="_parsed"/> while the file's length and write time are
    /// the ones it was parsed at — both as the walk found them, before the read, so a
    /// write that lands during the read leaves a stamp the next walk does not match.
    /// Only a settled file is answered or remembered that way: one written within
    /// <see cref="Settling"/> of the walk's start is parsed on every walk until it is
    /// not. A file that is not a run is remembered as none, because its content decided
    /// that; a file that could not be opened is not remembered at all, because that
    /// was the moment rather than the file.
    /// </para>
    /// </summary>
    private async Task<DeliveryRun?> ReadRunAsync(
        string dashboard,
        string worktree,
        FileInfo file,
        DateTime settledBefore,
        CancellationToken cancellationToken)
    {
        var length = file.Length;
        var written = file.LastWriteTimeUtc;
        var settled = written < settledBefore;

        if (settled && _parsed.TryGetValue(file.FullName, out var held) && held.Length == length && held.WrittenUtc == written)
        {
            return held.Run;
        }

        string json;

        try
        {
            json = await File.ReadAllTextAsync(file.FullName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var run = Parse(dashboard, worktree, json, written);

        // Not remembered until it has settled — see Settling. An entry an earlier walk
        // left stays, at a stamp this file no longer has, so it cannot be answered.
        if (settled) _parsed[file.FullName] = new ParsedFile(length, written, run);

        return run;
    }

    /// <summary>A file's content as a run, or null when it is not one.</summary>
    private DeliveryRun? Parse(string dashboard, string worktree, string json, DateTime writtenUtc)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind is not JsonValueKind.Object) return null;

            // The id is the one field without which the record is not a run: it is
            // what the dashboard resumes by and what a row is keyed on. The file's own
            // name is deliberately not a fallback — a file called run-x.json holding a
            // run whose id says otherwise is a file this reader does not understand.
            var id = Text(root, "id");

            if (string.IsNullOrWhiteSpace(id)) return null;

            var fileWritten = new DateTimeOffset(writtenUtc, TimeSpan.Zero);

            return new DeliveryRun(
                Id: id,
                Dashboard: dashboard,
                Worktree: worktree,
                WorktreeName: WorktreeName(worktree),
                EnvironmentId: _environmentId,
                Environment: _environment,
                SkillId: Text(root, "skillId") ?? string.Empty,
                Title: Text(root, "title") ?? id,
                Status: Text(root, "status") ?? string.Empty,
                ChangeKind: Text(root, "changeKind"),
                References: References(root),
                StartedAt: Moment(root, "startedAt"),
                UpdatedAt: Moment(root, "updatedAt") ?? fileWritten,
                Stages: Stages(root),
                TokenUsage: TokenUsage(root),
                Context: Context(root),
                InsightsByCategory: Insights(root, ByCategory),
                InsightsByServer: Insights(root, ByServer))
            {
                SessionIds = SessionIds(root),
                Trigger = Text(root, "trigger"),
                Schedule = Text(root, "schedule"),
                Repository = Text(root, "repo"),
                Verdicts = Verdicts(root),
                RunContext = ObjectText(root, "runContext"),
                Quality = DeliveryQualityFacts.Of(root),
                Approval = Approval(root)
            };
        }
    }

    /// <summary>
    /// The run's Personal Validation decision from its top-level <c>approval</c>, or null
    /// where there is none or every field of it is still empty — the shape
    /// <c>start_run</c> writes before any gate is decided.
    /// </summary>
    private static DeliveryRunApproval? Approval(JsonElement root)
    {
        if (!root.TryGetProperty("approval", out var approval) || approval.ValueKind is not JsonValueKind.Object) return null;

        var decision = Text(approval, "personalValidation");
        var note = Text(approval, "note");
        var choice = Text(approval, "choice");

        if (decision is null && note is null && choice is null) return null;

        return new DeliveryRunApproval(
            decision,
            note,
            Moment(approval, "decidedAt"),
            choice,
            Guid.TryParse(Text(approval, "followUpEntryId"), out var followUp) ? followUp : null);
    }

    /// <summary>
    /// The sync verdicts a sweep closed the run with, or empty where the file has none.
    /// A row without a unit is not one and is left out; every other value is carried as
    /// written, a missing one as null.
    /// </summary>
    private static IReadOnlyList<DeliverySyncUnitVerdict> Verdicts(JsonElement root)
    {
        if (!root.TryGetProperty("verdicts", out var rows) || rows.ValueKind is not JsonValueKind.Array) return [];

        return
        [
            .. rows.EnumerateArray()
                .Where(row => row.ValueKind is JsonValueKind.Object && !string.IsNullOrWhiteSpace(Text(row, "unit")))
                .Select(row => new DeliverySyncUnitVerdict(
                    Text(row, "unit")!,
                    Text(row, "kind"),
                    Text(row, "sync"),
                    Text(row, "syncFrom"),
                    Text(row, "verdict"),
                    Text(row, "action"),
                    Text(row, "link"),
                    row.TryGetProperty("chapters", out var chapters) && chapters.ValueKind is JsonValueKind.Array
                        ? [.. chapters.EnumerateArray()
                            .Where(chapter => chapter.ValueKind is JsonValueKind.Object && !string.IsNullOrWhiteSpace(Text(chapter, "chapter")))
                            .Select(chapter => new DeliverySyncChapterVerdict(Text(chapter, "chapter")!, Text(chapter, "verdict"), Text(chapter, "evidence")))]
                        : []))
        ];
    }

    /// <summary>The run's <c>sessionIds</c>, distinct and in the order written, or empty
    /// where the file has none — every dashboard before the surface took a session id.</summary>
    private static IReadOnlyList<string> SessionIds(JsonElement root) =>
        root.TryGetProperty("sessionIds", out var ids) && ids.ValueKind is JsonValueKind.Array
            ? [.. ids.EnumerateArray()
                .Where(id => id.ValueKind is JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()))
                .Select(id => id.GetString()!)
                .Distinct(StringComparer.Ordinal)]
            : [];

    /// <summary>Whether a stage name is one: not blank, and not the word a
    /// JavaScript writer uses for a value it did not have.</summary>
    private static bool Named([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name) && !string.Equals(name, "undefined", StringComparison.Ordinal);

    /// <summary>The folder name with its hash suffix removed. The hash is always the
    /// last eight hex characters after a hyphen; the slug before it may itself hold
    /// hyphens, which is why this is a suffix match and not a split.</summary>
    internal static string WorktreeName(string worktree) => HashSuffix().Replace(worktree, string.Empty);

    [GeneratedRegex("-[0-9a-f]{8}$")]
    private static partial Regex HashSuffix();

    /// <summary>
    /// What the run is linked to, gathered from the three places a run file says so
    /// and deduplicated: its own <c>githubIssue</c> field, the links its stages
    /// recorded, and the Backlog plan item its prompt names.
    /// <para>
    /// Ordered by what a reader asks first — what the run was for, then what it
    /// produced — rather than by where in the file each was found. Within a kind the
    /// order is the file's.
    /// </para>
    /// <para>
    /// The stage links are where the pull requests are: a run records the pull request
    /// it opened as a link on the stage that opened it, and the dashboard's tracker
    /// field holds only the item it started from. The same links also hold the
    /// dashboards and harness URLs a run used, which are dead ports on the next
    /// machine and are left out here — only a github.com issue or pull-request address
    /// becomes a reference.
    /// </para>
    /// </summary>
    private static IReadOnlyList<DeliveryRunReference> References(JsonElement root)
    {
        var found = new List<DeliveryRunReference>();

        if (root.TryGetProperty("githubIssue", out var issue) && issue.ValueKind is JsonValueKind.Object)
        {
            var url = Text(issue, "url");
            var number = Integer(issue, "number");

            if (url is not null || number is not null)
            {
                var kind = KindOf(url);

                found.Add(new DeliveryRunReference(
                    kind,
                    number is { } value ? Label(kind, (int)value) : "GitHub",
                    Text(issue, "title"),
                    url,
                    Text(issue, "repo") ?? RepositoryOf(url)));
            }
        }

        if (root.TryGetProperty("stages", out var stages) && stages.ValueKind is JsonValueKind.Array)
        {
            foreach (var stage in stages.EnumerateArray())
            {
                if (stage.ValueKind is not JsonValueKind.Object) continue;
                if (!stage.TryGetProperty("links", out var links) || links.ValueKind is not JsonValueKind.Array) continue;

                foreach (var link in links.EnumerateArray())
                {
                    if (link.ValueKind is not JsonValueKind.Object) continue;

                    var url = Text(link, "url");

                    if (GitHubItem().Match(url ?? string.Empty) is not { Success: true, Index: 0 } match) continue;

                    var kind = KindOf(url);
                    var number = int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                    var title = Text(link, "description");

                    found.Add(new DeliveryRunReference(
                        kind,
                        Label(kind, number),
                        string.IsNullOrWhiteSpace(title) ? null : title,
                        url,
                        $"{match.Groups[1].Value}/{match.Groups[2].Value}"));
                }
            }
        }

        // The run's own closing summary, last: a run that opened a pull request
        // often states its address there and nowhere else — 62 of the 325 files on
        // the profile this was written against name one only here. An address
        // somebody wrote down is a recorded fact rather than an inference, and the
        // summary is the one prose field that is about what the run delivered, which
        // is why it is read and the stage outputs are not.
        foreach (Match match in GitHubItem().Matches(Text(root, "summary") ?? string.Empty))
        {
            var kind = KindOf(match.Value);

            found.Add(new DeliveryRunReference(
                kind,
                Label(kind, int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)),
                Title: null,
                match.Value,
                $"{match.Groups[1].Value}/{match.Groups[2].Value}"));
        }

        if (PlanItem(root) is { } task) found.Add(task);

        return
        [
            .. found
                // Keyed by what the reference is, not by where it was found: a run's
                // own tracker field and a stage link can name the same pull request,
                // and one pull request is one reference. The first wins, which is the
                // one with the better title: the tracker field carries the item's own,
                // a stage link carries whatever the run wrote beside it.
                .GroupBy(reference => (reference.Kind, reference.Repository, reference.Label), TupleComparer)
                .Select(group => group.First())
                .OrderBy(reference => reference.Kind)
        ];
    }

    private static readonly IEqualityComparer<(DeliveryRunReferenceKind Kind, string? Repository, string Label)> TupleComparer =
        EqualityComparer<(DeliveryRunReferenceKind, string?, string)>.Default;

    /// <summary>
    /// The Backlog entry the run was started from, where its prompt names one. Two
    /// markers can, both the product's own: the line the app puts on every entry it
    /// copies, which names the entry by its stored id (<c>EntryRunMarker</c>), and the
    /// import plan's plan item marker (<c>.devbook/design/content-editing.md</c> and the
    /// import plan's grammar), which names it by plan and item. They are the only things
    /// in a run file that name a Backlog entry — so they are read rather than guessed,
    /// and a run started any other way simply has none.
    /// <para>
    /// An imported entry copied out of the app carries both, and they name the same
    /// entry, so both land on one reference. The plan item keeps the label it always
    /// had; an entry named by id alone is called by the title under the line, since a
    /// Guid is not what a reader knows their task by.
    /// </para>
    /// </summary>
    private static DeliveryRunReference? PlanItem(JsonElement root)
    {
        var prompt = Text(root, "originalPrompt");

        if (RunEntryMarkers.In(prompt) is not { } named) return null;

        // No address in either case: a Backlog entry is in this product, not on a
        // page. A surface that can open one wires that itself, from the id or from
        // the plan and the item.
        if (named is { Plan: { } plan, Item: { } item })
        {
            return new DeliveryRunReference(
                DeliveryRunReferenceKind.Task,
                item,
                $"Plan {plan}",
                Url: null,
                Repository: null,
                Plan: plan,
                EntryId: named.EntryId);
        }

        if (named.EntryId is not { } id) return null;

        return new DeliveryRunReference(
            DeliveryRunReferenceKind.Task,
            TitleUnder(prompt!, named.EntryMarkerEnd) ?? id.ToString()[..8],
            Title: null,
            Url: null,
            Repository: null,
            EntryId: id);
    }

    /// <summary>The first line written under the entry marker, heading marks dropped:
    /// the copied entry's title, which is how the app writes one. The rest of the
    /// marker's own line — its closing colon — is not a title.</summary>
    private static string? TitleUnder(string prompt, int markerEnd)
    {
        var lineEnd = prompt.IndexOf('\n', markerEnd);

        if (lineEnd < 0) return null;

        var line = prompt[(lineEnd + 1)..]
            .Split('\n')
            .Select(candidate => candidate.Trim().TrimStart('#').Trim())
            .FirstOrDefault(candidate => candidate.Length > 0);

        return string.IsNullOrEmpty(line) ? null : line;
    }

    /// <summary>A pull request when the address says so, an issue otherwise: a
    /// dashboard files both under one field and only the path tells them apart.</summary>
    private static DeliveryRunReferenceKind KindOf(string? url) =>
        url?.Contains("/pull/", StringComparison.OrdinalIgnoreCase) is true
            ? DeliveryRunReferenceKind.PullRequest
            : DeliveryRunReferenceKind.Issue;

    /// <summary>What the reference is called: <c>#128</c> for an issue and
    /// <c>PR #74</c> for a pull request, which is how this product's own integration
    /// references are labelled.</summary>
    private static string Label(DeliveryRunReferenceKind kind, int number) =>
        kind is DeliveryRunReferenceKind.PullRequest ? $"PR #{number}" : $"#{number}";

    private static string? RepositoryOf(string? url) =>
        GitHubItem().Match(url ?? string.Empty) is { Success: true, Index: 0 } match
            ? $"{match.Groups[1].Value}/{match.Groups[2].Value}"
            : null;

    [GeneratedRegex(@"https?://github\.com/([\w.-]+)/([\w.-]+)/(?:pull|issues)/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubItem();

    /// <summary>
    /// The stages, named. An older generation of the dashboard stored them nameless —
    /// <c>start_run</c> kept the list and the names went to <c>phaseDoneCounts</c>,
    /// whose keys are in stage order — so a nameless stage takes the key at its own
    /// position, and only a stage with neither gets a positional stand-in.
    /// </summary>
    private static IReadOnlyList<DeliveryRunStage> Stages(JsonElement root)
    {
        if (!root.TryGetProperty("stages", out var stages) || stages.ValueKind is not JsonValueKind.Array) return [];

        var phaseNames = root.TryGetProperty("phaseDoneCounts", out var phases) && phases.ValueKind is JsonValueKind.Object
            ? phases.EnumerateObject().Select(phase => phase.Name).ToList()
            : [];

        // A list that is not in stage order is not a list of stage names. Found on a
        // real profile: a writer that lost its stage names once filed every count
        // under the key "undefined" — one key for six stages — and the third stage
        // of that run came out named after JavaScript's missing value. A key that is
        // that word, or blank, is an artefact of the writer rather than a name, and
        // once the list holds one nothing about its positions can be trusted.
        if (phaseNames.Any(name => !Named(name))) phaseNames = [];

        var read = new List<DeliveryRunStage>();
        var delegated = DelegatedAgents(root);
        var toolCalls = ToolCallsByStage(root);
        var index = 0;

        foreach (var stage in stages.EnumerateArray())
        {
            var position = index++;

            if (stage.ValueKind is not JsonValueKind.Object) continue;

            var name = Text(stage, "name");

            if (!Named(name))
            {
                name = position < phaseNames.Count ? phaseNames[position] : $"Stage {position + 1}";
            }

            read.Add(new DeliveryRunStage(
                name,
                Text(stage, "status") ?? string.Empty,
                Integer(stage, "durationMs"),
                (int)(Integer(stage, "doneCount") ?? 0))
            {
                Agents = StageAgents(stage, delegated.Where(agent => InStage(agent.Index, agent.Stage, position, name))),
                SubAgentRuns =
                [
                    .. delegated
                        .Where(agent => InStage(agent.Index, agent.Stage, position, name))
                        .Select(agent => new DeliveryRunSubAgentRun(agent.Name, agent.Model, agent.DurationMs, agent.Tokens, agent.ToolCalls, agent.Failed) { EndedAt = agent.EndedAt })
                ],
                ToolCalls = toolCalls.Count(call => InStage(call.Index, call.Stage, position, name)),
                Execution = ObjectText(stage, "execution"),
                Round = ExecutionCount(stage, "round"),
                Blockers = ExecutionCount(stage, "blockers"),
                DefectsFound = ExecutionCount(stage, "defectsFound"),
                StartedAt = Moment(stage, "startedAt"),
                CompletedAt = Moment(stage, "completedAt"),
                Evidence = StageEvidence(stage),
                Scenarios = StageScenarios(stage),
                Links = StageLinks(stage)
            });
        }

        return read;
    }

    /// <summary>Whether a record belongs to a stage: by index where it has one, by name
    /// where it has only that.</summary>
    private static bool InStage(int? index, string? stage, int position, string name) =>
        index == position || (index is null && stage == name);

    /// <summary>Every tool call the run's insights filed under a stage, by index or by
    /// name; a call filed under neither ran outside any stage.</summary>
    private static List<(int? Index, string? Stage)> ToolCallsByStage(JsonElement root)
    {
        var calls = new List<(int? Index, string? Stage)>();

        if (!root.TryGetProperty("insights", out var insights) || insights.ValueKind is not JsonValueKind.Array) return calls;

        foreach (var insight in insights.EnumerateArray())
        {
            if (insight.ValueKind is not JsonValueKind.Object || Text(insight, "kind") is not "tool") continue;

            var index = Integer(insight, "stageIndex") is { } value ? (int?)value : null;
            var stage = Text(insight, "stageName");

            if (index is null && !Named(stage)) continue;

            calls.Add((index, stage));
        }

        return calls;
    }

    /// <summary>
    /// The scenario parts a stage reported running (BL2): each object in its
    /// <c>evidence</c> list with a stem or a part, its fields as sent. Anything
    /// else in the list — a string, an object naming neither — is skipped rather
    /// than drawn as an empty row.
    /// </summary>
    private static IReadOnlyList<DeliveryScenarioEvidence> StageEvidence(JsonElement stage)
    {
        if (!stage.TryGetProperty("evidence", out var evidence) || evidence.ValueKind is not JsonValueKind.Array) return [];

        var read = new List<DeliveryScenarioEvidence>();

        foreach (var part in evidence.EnumerateArray())
        {
            if (part.ValueKind is not JsonValueKind.Object) continue;

            var stem = Text(part, "stem");
            var anchor = Text(part, "part");
            if (string.IsNullOrWhiteSpace(stem) && string.IsNullOrWhiteSpace(anchor)) continue;

            read.Add(new DeliveryScenarioEvidence(stem, anchor, Text(part, "outcome"), Text(part, "runAt")));
        }

        return read;
    }

    /// <summary>
    /// The scenarios a stage reported (<c>scenarios</c>), each with the screenshot
    /// paths it sent as its evidence. A scenario is drawn by its name, so one without
    /// a name is skipped; a path that is not text is dropped from its list rather
    /// than costing the scenario its row.
    /// </summary>
    private static IReadOnlyList<DeliveryScenario> StageScenarios(JsonElement stage)
    {
        if (!stage.TryGetProperty("scenarios", out var scenarios) || scenarios.ValueKind is not JsonValueKind.Array) return [];

        var read = new List<DeliveryScenario>();

        foreach (var scenario in scenarios.EnumerateArray())
        {
            if (scenario.ValueKind is not JsonValueKind.Object) continue;
            if (Text(scenario, "name") is not { } name || string.IsNullOrWhiteSpace(name)) continue;

            IReadOnlyList<string> paths = scenario.TryGetProperty("evidence", out var evidence) && evidence.ValueKind is JsonValueKind.Array
                ?
                [
                    .. evidence.EnumerateArray()
                        .Where(path => path.ValueKind is JsonValueKind.String)
                        .Select(path => path.GetString()!)
                        .Where(path => !string.IsNullOrWhiteSpace(path))
                ]
                : [];

            read.Add(new DeliveryScenario(name, Text(scenario, "status") ?? string.Empty, Text(scenario, "notes"), paths));
        }

        return read;
    }

    /// <summary>
    /// The links a stage recorded (<c>links</c>), its fields as sent. A link with no
    /// url points nowhere and is skipped; one with no label is kept, and the panel
    /// shows its url in the label's place.
    /// <para>
    /// Only an absolute <c>http</c>, <c>https</c> or <c>file</c> address is kept. A run
    /// file is written by an agent, and the panel draws each link as an anchor, so a
    /// <c>javascript:</c> or <c>data:</c> address would run in the app the moment a
    /// person pressed it. Refused here, once, so no surface that reads a stage's links
    /// can draw one.
    /// </para>
    /// </summary>
    private static IReadOnlyList<DeliveryStageLink> StageLinks(JsonElement stage)
    {
        if (!stage.TryGetProperty("links", out var links) || links.ValueKind is not JsonValueKind.Array) return [];

        var read = new List<DeliveryStageLink>();

        foreach (var link in links.EnumerateArray())
        {
            if (link.ValueKind is not JsonValueKind.Object) continue;
            if (Text(link, "url") is not { } url || !IsFollowable(url)) continue;

            read.Add(new DeliveryStageLink(Text(link, "label"), url, Text(link, "description")));
        }

        return read;
    }

    /// <summary>Whether an address is one the panel may draw as an anchor: absolute,
    /// and http, https or file.</summary>
    private static bool IsFollowable(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeFile);

    /// <summary>
    /// Every delegated agent the run's insights recorded, with the stage it ran in —
    /// by index where the record has one, by name where it has only that — and what
    /// the call cost where the record says. A record with neither stage nor index ran
    /// outside any stage and belongs to none.
    /// </summary>
    private static List<(int? Index, string? Stage, string Name, string? Model, bool Failed, long? DurationMs, long? Tokens, int? ToolCalls, DateTimeOffset? EndedAt)> DelegatedAgents(JsonElement root)
    {
        var agents = new List<(int? Index, string? Stage, string Name, string? Model, bool Failed, long? DurationMs, long? Tokens, int? ToolCalls, DateTimeOffset? EndedAt)>();

        if (!root.TryGetProperty("insights", out var insights) || insights.ValueKind is not JsonValueKind.Array) return agents;

        foreach (var insight in insights.EnumerateArray())
        {
            if (insight.ValueKind is not JsonValueKind.Object || Text(insight, "kind") is not "agent") continue;

            var name = Text(insight, "agentDisplayName") is { Length: > 0 } display ? display : Text(insight, "agentName");

            if (string.IsNullOrWhiteSpace(name)) continue;

            var index = Integer(insight, "stageIndex") is { } value ? (int?)value : null;
            var stage = Text(insight, "stageName");

            if (index is null && !Named(stage)) continue;

            agents.Add((
                index,
                stage,
                name,
                Text(insight, "model") is { Length: > 0 } model ? model : null,
                Failed(insight),
                Integer(insight, "durationMs"),
                Integer(insight, "totalTokens"),
                Integer(insight, "totalToolCalls") is { } calls ? (int)calls : null,
                Moment(insight, "endedAt")));
        }

        return agents;
    }

    /// <summary>
    /// A stage's agents: each one that ran, once per model it ran on, counted; then
    /// each name the stage declared that no record shows running. A declared
    /// <c>architecture:architect</c> is the same agent a record calls <c>architect</c>,
    /// so it is not listed a second time.
    /// </summary>
    private static IReadOnlyList<DeliveryRunStageAgent> StageAgents(
        JsonElement stage,
        IEnumerable<(int? Index, string? Stage, string Name, string? Model, bool Failed, long? DurationMs, long? Tokens, int? ToolCalls, DateTimeOffset? EndedAt)> ran)
    {
        var agents = ran
            .GroupBy(agent => (agent.Name, agent.Model))
            .Select(group => new DeliveryRunStageAgent(group.Key.Name, group.Key.Model, group.Count(), group.Count(agent => agent.Failed)))
            .ToList();

        if (stage.TryGetProperty("agents", out var declared) && declared.ValueKind is JsonValueKind.Array)
        {
            foreach (var entry in declared.EnumerateArray())
            {
                var name = entry.ValueKind switch
                {
                    JsonValueKind.String => entry.GetString(),
                    JsonValueKind.Object => Text(entry, "name") ?? Text(entry, "agentName"),
                    _ => null
                };

                if (string.IsNullOrWhiteSpace(name) || agents.Any(agent => SameAgent(agent.Name, name))) continue;

                agents.Add(new DeliveryRunStageAgent(name, null, 0, 0));
            }
        }

        return agents;
    }

    private static bool SameAgent(string recorded, string declared) =>
        string.Equals(recorded, declared, StringComparison.OrdinalIgnoreCase)
        || declared.EndsWith($":{recorded}", StringComparison.OrdinalIgnoreCase)
        || recorded.EndsWith($":{declared}", StringComparison.OrdinalIgnoreCase);

    private static DeliveryRunTokenUsage? TokenUsage(JsonElement root)
    {
        if (!root.TryGetProperty("tokenUsage", out var usage) || usage.ValueKind is not JsonValueKind.Object) return null;

        var byStage = new List<DeliveryRunStageTokens>();

        if (usage.TryGetProperty("byStage", out var stages) && stages.ValueKind is JsonValueKind.Object)
        {
            // Keyed by stage index as strings, and written in the order the stages
            // were reached — which is stage order. Sorted numerically anyway rather
            // than trusting the writer's property order, because "10" before "2" is
            // exactly the mistake an ordinal sort would make on a run long enough to
            // have ten stages.
            foreach (var stage in stages.EnumerateObject().OrderBy(stage => int.TryParse(stage.Name, out var n) ? n : int.MaxValue))
            {
                if (stage.Value.ValueKind is not JsonValueKind.Object) continue;

                // The stage's own name where it has one; its position where it is
                // blank, which the same writer that loses stage names also does. The
                // key is a zero-based index and the stage list above numbers from one,
                // so the two agree only with the one added — found by QA, where "Stage
                // 1" in the token lines was the list's "Stage 2".
                var stageName = Text(stage.Value, "stageName");
                var label = Named(stageName)
                    ? stageName
                    : int.TryParse(stage.Name, out var index) ? $"Stage {index + 1}" : $"Stage {stage.Name}";

                byStage.Add(new DeliveryRunStageTokens(
                    label,
                    Tokens(stage.Value, "total"),
                    Tokens(stage.Value, "subAgent")));
            }
        }

        var models = usage.TryGetProperty("models", out var list) && list.ValueKind is JsonValueKind.Array
            ? list.EnumerateArray().Where(model => model.ValueKind is JsonValueKind.String).Select(model => model.GetString()!).ToList()
            : [];

        return new DeliveryRunTokenUsage(Tokens(usage, "total"), Tokens(usage, "subAgent"), byStage, models);
    }

    private static DeliveryRunTokens Tokens(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var bucket) || bucket.ValueKind is not JsonValueKind.Object)
        {
            return new DeliveryRunTokens(0, 0, 0, 0, 0, 0);
        }

        return new DeliveryRunTokens(
            Integer(bucket, "modelCalls") ?? 0,
            Integer(bucket, "inputTokens") ?? 0,
            Integer(bucket, "outputTokens") ?? 0,
            Integer(bucket, "reasoningTokens") ?? 0,
            Integer(bucket, "cacheReadTokens") ?? 0,
            Integer(bucket, "cacheWriteTokens") ?? 0);
    }

    private static DeliveryRunContext? Context(JsonElement root)
    {
        if (!root.TryGetProperty("context", out var context) || context.ValueKind is not JsonValueKind.Object) return null;

        return new DeliveryRunContext(
            Integer(context, "currentTokens") ?? 0,
            Integer(context, "tokenLimit") ?? 0,
            Integer(context, "peakTokens") ?? 0)
        {
            Compactions = context.TryGetProperty("compactions", out var compactions) && compactions.ValueKind is JsonValueKind.Array
                ? compactions.GetArrayLength()
                : 0
        };
    }

    /// <summary>
    /// The insight list summed by one key, largest group first. Summed here rather than
    /// carried, and that is a deliberate loss: the largest file on this machine holds a
    /// thousand insight records of one tool call each, and a row wants "31,639 shell
    /// calls, 2 hours" rather than the list. Anything a surface would want to say about
    /// them is a total per category or per server, and both are produced from one
    /// pass.
    /// </summary>
    private static IReadOnlyList<DeliveryRunInsightGroup> Insights(JsonElement root, Func<JsonElement, string?> key)
    {
        if (!root.TryGetProperty("insights", out var insights) || insights.ValueKind is not JsonValueKind.Array) return [];

        var groups = new Dictionary<string, (int Count, long Duration, int Failed)>(StringComparer.Ordinal);

        foreach (var insight in insights.EnumerateArray())
        {
            if (insight.ValueKind is not JsonValueKind.Object) continue;

            var name = key(insight);

            if (name is null) continue;

            var current = groups.GetValueOrDefault(name);

            groups[name] = (
                current.Count + 1,
                current.Duration + (Integer(insight, "durationMs") ?? 0),
                current.Failed + (Failed(insight) ? 1 : 0));
        }

        return
        [
            .. groups
                .Select(group => new DeliveryRunInsightGroup(group.Key, group.Value.Count, group.Value.Duration, group.Value.Failed))
                .OrderByDescending(group => group.Count)
                .ThenBy(group => group.Name, StringComparer.Ordinal)
        ];
    }

    /// <summary>Every insight has a category: a tool call carries the dashboard's,
    /// and a delegated agent — which the dashboard files without one — is its own.</summary>
    private static string ByCategory(JsonElement insight) =>
        Text(insight, "category") ?? (Text(insight, "kind") is "agent" ? "Agents" : "Other");

    /// <summary>Only an MCP tool call has a server; a built-in tool is null here and
    /// therefore in no group, which is what "by MCP server" means.</summary>
    private static string? ByServer(JsonElement insight) =>
        Text(insight, "mcpServerName") is { Length: > 0 } server ? server : null;

    /// <summary>A tool call that reported <c>success: false</c>, or an agent that did
    /// not complete. A record that says neither is not counted as failed — absence of
    /// the flag is not a verdict.</summary>
    private static bool Failed(JsonElement insight)
    {
        if (insight.TryGetProperty("success", out var success)) return success.ValueKind is JsonValueKind.False;

        return Text(insight, "kind") is "agent" && Text(insight, "status") is { } status
            && !string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>ISO-8601 text, which is how the dashboards date everything. Null for
    /// a missing or unparseable value rather than a default date a reader would take
    /// for a real one.</summary>
    private static DateTimeOffset? Moment(JsonElement root, string name) =>
        Text(root, name) is { } text && DateTimeOffset.TryParse(text, null, System.Globalization.DateTimeStyles.AssumeUniversal, out var moment)
            ? moment
            : null;

    /// <summary>A whole number, or a fractional one rounded — a duration measured in
    /// milliseconds is occasionally written with a fraction, and losing half a
    /// millisecond is better than losing the stage.</summary>
    private static long? Integer(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind is not JsonValueKind.Number) return null;

        if (value.TryGetInt64(out var number)) return number;

        return value.TryGetDouble(out var fraction) && double.IsFinite(fraction) ? (long)Math.Round(fraction) : null;
    }

    /// <summary>
    /// One of the counts a stage's <c>execution</c> reports for its pass — the round,
    /// Review's blockers, Verify's defects — or null where the execution is not an
    /// object or does not carry it as a whole number from zero up. Absent stays absent:
    /// a run file from before the delivery phases sent these never reads as a clean
    /// round, and a value a hand-edit broke is no count rather than a guessed one.
    /// </summary>
    private static int? ExecutionCount(JsonElement stage, string name) =>
        stage.TryGetProperty("execution", out var execution)
        && execution.ValueKind is JsonValueKind.Object
        && execution.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.Number
        && value.TryGetInt32(out var count)
        && count >= 0
            ? count
            : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>An object property as its JSON text, or null where it is absent or is
    /// not an object — the contract sends nothing else, and a hand-edit that made one a
    /// string costs that field rather than the run.</summary>
    private static string? ObjectText(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Object
            ? value.GetRawText()
            : null;

    /// <summary>One file as it was last parsed: the stamp it was parsed at, and the
    /// run it was, or null for a file that is not one.</summary>
    private sealed record ParsedFile(long Length, DateTime WrittenUtc, DeliveryRun? Run);
}
