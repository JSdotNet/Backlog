using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;
using Backlog.Infrastructure.Claude.Transcripts;
using Backlog.Modules.Sessions.Contracts;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// The Claude sessions a machine can account for, read from what Claude Code leaves in the
/// user profile: <c>sessions/&lt;pid&gt;.json</c>, one file per running session and the only
/// evidence one is live, and <c>projects/&lt;slug&gt;/&lt;id&gt;.jsonl</c>, the transcript of
/// each session ever run, whose <c>cwd</c> gives the folder the slug cannot be decoded back to.
/// <para>
/// Every session is stamped from the desktop app's store (<see cref="ClaudeDesktopSessions"/>)
/// at both reading depths; the open ones are exempt from the cap.
/// </para>
/// </summary>
internal sealed class ClaudeSessionReader
{
    /// <summary>
    /// Within one reading, when several records describe one session, the one the agent wrote
    /// most recently describes it (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>,
    /// local ADR 0079). The effect is the most recently written live file speaking for its
    /// session; <c>ClaudeTranscripts.Newest()</c> keeps the same rule for transcripts.
    /// </summary>
    internal static readonly Effect TheLatestRecordDescribesTheSession =
        Rule.Effect("sessions.session-log.the-latest-record-describes-the-session");

    /// <summary>A list reading describes every Claude session the desktop app holds open,
    /// however far down the newest sessions it sits. The effect is the open transcripts set
    /// apart before the room the limit leaves is worked out, in <see cref="ReadAsync"/>.</summary>
    internal static readonly Effect AnOpenSessionIsNeverDroppedByTheSessionLimit =
        Rule.Effect("sessions.session-log.an-open-session-is-never-dropped-by-the-session-limit");

    /// <summary>What a transcript that was not opened is taken to state: nothing.</summary>
    private static readonly TranscriptFacts Unread = new(string.Empty, null, null);

    private readonly string _home;
    private readonly string _environmentId;
    private readonly string _environment;
    private readonly TimeProvider _clock;

    /// <summary>What every transcript this reader has read was found to say, by path,
    /// and — for the few most recently written — where the read stopped and the fold
    /// it left. In front of the disk cache, which stays the layer that survives a
    /// restart. The rules it remembers on are the activity reader's too, so they have
    /// one home: <see cref="ResumableFileMemory{TFold, TValue}"/>.</summary>
    private readonly ResumableFileMemory<ClaudeFactsFold, TranscriptFacts> _remembered;

    /// <summary>The environment arrives as an id and a name: a device's identity outlives
    /// what the machine is called. The cache is optional; without it every transcript is
    /// opened on every read. The opener is a test's seam; a host leaves it to
    /// <see cref="TranscriptTail.OpenShared"/>.</summary>
    internal ClaudeSessionReader(
        string home,
        string environmentId,
        string environment,
        TimeProvider clock,
        ITranscriptFactsCache? facts = null,
        Func<string, Stream>? open = null)
    {
        _home = home;
        _environmentId = environmentId;
        _environment = environment;
        _clock = clock;
        _remembered = new ResumableFileMemory<ClaudeFactsFold, TranscriptFacts>(
            open ?? TranscriptTail.OpenShared,
            parser => parser.Facts(),

            // What a cut-short read may still say is the parser's to answer.
            parser => (parser ?? new ClaudeFactsFold()).Interrupted(),
            (path, length, writtenAt) => facts?.TryRead(path, length, writtenAt),
            (path, length, writtenAt, found) => facts?.Write(path, length, writtenAt, found));
    }

    /// <summary>What this reader is called when it cannot be read.</summary>
    internal static string Name => "Claude";

    /// <summary>The sessions under this reader's own folder.</summary>
    internal Task<SessionReading> ReadAsync(
        AgentSessionQuery query,
        ClaudeDesktopSessions desktop,
        CancellationToken cancellationToken) =>
        ReadAsync(query, desktop, [_home], cancellationToken);

    /// <summary>
    /// The sessions under every one of <paramref name="homes"/> — <c>~/.claude</c> and each
    /// Claude account's config folder — read as one profile: one cap over all of them, one row
    /// per session wherever it is filed, and one count of the sessions found.
    /// </summary>
    internal async Task<SessionReading> ReadAsync(
        AgentSessionQuery query,
        ClaudeDesktopSessions desktop,
        IReadOnlyList<string> homes,
        CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var live = await ReadLiveAsync(homes, now, desktop, cancellationToken).ConfigureAwait(false);
        var transcripts = Transcripts(homes);

        // A timestamps reading opens no transcript, live or past: the walk's metadata
        // and the live files already answer every field it promises.
        var opens = query.Detail is AgentSessionDetail.Full;

        // Keyed by session id so a live session is not also listed as its own
        // finished transcript. The live file is the better record of the two: it
        // knows the session's name and the folder without being parsed for it — but
        // it holds nothing to count turns from and does not say which branch the
        // session is on, so the transcript it displaces is read for those two facts
        // before it is dropped from the list.
        IReadOnlyList<AgentSession> counted = opens
            ? await WithTranscriptFactsAsync(live, transcripts, now, cancellationToken).ConfigureAwait(false)
            : live;

        var seen = live.Select(session => session.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // A horizon reading is the whole of the history inside the horizon, decided on
        // the file's own timestamp before anything is opened — the same instant the
        // row's LastActivityAt is read from, so nothing inside the window is filtered
        // out by a cheaper clock than the one that would have put it in. A live session
        // is inside every horizon: it is being written to now.
        var history = transcripts
            .Where(transcript => !seen.Contains(transcript.Key))
            .Select(transcript => transcript.Value)
            .Where(transcript => query.Horizon is not { } horizon || transcript.LastWriteTimeUtc >= horizon.UtcDateTime)
            .ToList();

        // A live session is never dropped by the cap. It is the row a reader opened
        // this surface for, and there are only ever as many as the machine is running.
        // A horizon reading has no cap: the count it feeds is only right if it is over
        // everything, and the facts cache is what makes that affordable on a refresh.
        //
        // An open session is never dropped by it either, for the same reason: it is in
        // the desktop app's sidebar, which is where a reader of the Open view is looking,
        // and the desktop app keeps sessions there for weeks after they stop being among
        // the newest hundred. They are read beside the cap rather than inside it, so the
        // room is computed over the rest and the newest hundred stay the newest hundred.
        List<FileInfo> exempt = [];
        if (query.IsNewest)
        {
            exempt = AnOpenSessionIsNeverDroppedByTheSessionLimit.Apply(exempt, (history, desktop), static (_, read) =>
                [.. read.history.Where(transcript => read.desktop.IsOpen(Path.GetFileNameWithoutExtension(transcript.Name)))]);
        }

        var capped = history.Except(exempt).OrderByDescending(file => file.LastWriteTimeUtc).ToList();
        var room = query.CapOf(Math.Max(0, AgentSessionLimits.PerAgent - live.Count)) ?? capped.Count;

        // The open sessions older than the newest one the cap dropped: the ones listed
        // only because they are open. Any open session newer than that is among the
        // most recent anyway, since nothing newer than it was left out.
        var beyondCap = capped.Count > room
            ? exempt.Count(transcript => transcript.LastWriteTimeUtc < capped[room].LastWriteTimeUtc)
            : 0;

        var chosen = capped
            .Take(room)
            .Concat(exempt)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ToList();
        var past = await ReadHistoryAsync(chosen, desktop, opens, now, cancellationToken).ConfigureAwait(false);

        _remembered.Prune(transcripts.Values.Select(transcript => transcript.FullName));

        // Sessions found, not files found. A session filed under two folders was never
        // two sessions, and counting it twice would have the subtitle overstate what
        // this machine has been doing.
        return new SessionReading([.. counted, .. past], live.Count + history.Count) { OpenBeyondCap = beyondCap };
    }

    /// <summary>
    /// The live sessions, each with the turn count and branch only its transcript knows; a
    /// session too new to have a transcript keeps both null.
    /// <para>
    /// The branch goes on the wire, so a null here is a null on every other machine. The
    /// folder is not taken: the live file's <c>cwd</c> is where the session runs, the
    /// transcript's where it started.
    /// </para>
    /// </summary>
    private async Task<List<AgentSession>> WithTranscriptFactsAsync(
        IReadOnlyList<AgentSession> live,
        IReadOnlyDictionary<string, FileInfo> transcripts,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var read = new List<AgentSession>(live.Count);

        foreach (var session in live)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!transcripts.TryGetValue(session.Id, out var transcript))
            {
                read.Add(session);

                continue;
            }

            var facts = await ReadTranscriptAsync(transcript, now, cancellationToken).ConfigureAwait(false);

            read.Add(WithWork(session with { Branch = facts.Branch, TurnCount = facts.Turns }, facts));
        }

        return read;
    }

    /// <summary>
    /// One transcript per session, keyed by the session's id so a live file's id can look it
    /// up; nothing is opened here. Which file speaks for a session filed under two project
    /// folders or two Claude homes is <see cref="ClaudeTranscripts"/>' rule: the more recently
    /// written, a tie going to the path that sorts first, or the earlier home.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-session-appears-once</remarks>
    private static Dictionary<string, FileInfo> Transcripts(IReadOnlyList<string> homes)
    {
        var found = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var home in homes)
        {
            foreach (var (sessionId, file) in ClaudeTranscripts.Newest(home))
            {
                if (!found.TryGetValue(sessionId, out var held) || file.LastWriteTimeUtc > held.LastWriteTimeUtc) found[sessionId] = file;
            }
        }

        return found;
    }

    private async Task<IReadOnlyList<AgentSession>> ReadLiveAsync(
        IReadOnlyList<string> homes,
        DateTimeOffset now,
        ClaudeDesktopSessions desktop,
        CancellationToken cancellationToken)
    {
        var sessions = new List<AgentSession>();

        // Folder by folder, each in name order, so which of two files claiming one session is
        // met first does not depend on the directory walk.
        var files = homes
            .Select(home => new DirectoryInfo(Path.Combine(home, "sessions")))
            .Where(folder => folder.Exists)
            .SelectMany(folder => folder.EnumerateFiles("*.json").OrderBy(file => file.Name, StringComparer.Ordinal));

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The read is inside the guard, not just the parse. A live-session file
            // is being written by the process it describes, so opening one can lose
            // the race and throw a sharing violation — and letting that out of here
            // costs every Claude session rather than the one row, because the caller
            // reads an IOException as "this agent's folder cannot be read". A
            // half-written file and a momentarily locked one are the same ordinary
            // event and get the same proportionate answer.
            string json;

            try
            {
                json = await File.ReadAllTextAsync(file.FullName, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            var session = FromLiveFile(json, file, now, desktop);

            if (session is not null) sessions.Add(session);
        }

        // The folder holds a file per process, and a resumed session comes back under a
        // new process id while its old file stays; the most recently written file is the
        // process that is running.
        return [.. sessions
            .GroupBy(session => session.Id, StringComparer.OrdinalIgnoreCase)
            .Select(Latest)];
    }

    /// <summary>The one of a session's live files that speaks for it: the most recently
    /// written, where the rule holds.</summary>
    private static AgentSession Latest(IEnumerable<AgentSession> duplicates)
    {
        var claims = duplicates.ToList();
        return TheLatestRecordDescribesTheSession.Apply(claims[0], claims, static (_, all) => all.MaxBy(session => session.LastActivityAt)!);
    }

    /// <summary>
    /// One live-session file, or null when it is not one. Null rather than a throw:
    /// these files are written by another process while this one reads them, so a
    /// half-written or unrecognised file is an ordinary event and losing one row is
    /// the proportionate response to it.
    /// </summary>
    private AgentSession? FromLiveFile(string json, FileInfo file, DateTimeOffset now, ClaudeDesktopSessions desktop)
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

            var id = ClaudeJson.Text(root, "sessionId");

            if (string.IsNullOrWhiteSpace(id)) return null;

            var folder = ClaudeJson.Text(root, "cwd") ?? string.Empty;
            var name = ClaudeJson.Text(root, "name");

            // The file's own timestamp, not the session's start: a running session
            // rewrites this file as it goes, which is exactly what "last activity"
            // means here.
            var lastActivity = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);

            // The live file names its desktop record by the desktop app's own id, which
            // is the fallback where no record names this session's CLI id. The stamp
            // survives the transcript facts taken onto this session later: those are
            // record expressions over it.
            var record = desktop.For(id, ClaudeJson.NonBlankText(root, "hostSessionId"));

            return Stamped(new AgentSession(
                Id: id,
                Kind: AgentSessionKind.Claude,
                EnvironmentId: _environmentId,
                Environment: _environment,
                Title: string.IsNullOrWhiteSpace(name) ? TitleOf(folder, id) : name,
                WorkingFolder: folder,
                Repository: null,

                // A live file names no branch, and the folder sitting right here is
                // not one: a path leaf that looks like a worktree name is a guess, and
                // a guessed branch arrives on another machine indistinguishable from a
                // recorded one. The caller fills this in from the session's transcript
                // where there is one; see WithTranscriptFactsAsync.
                Branch: null,
                StartedAt: Started(root),
                LastActivityAt: lastActivity,
                State: AgentSessionStates.Of(lastActivity, now),

                // Nothing in a live file is countable. Filled in from the same
                // transcript, in the same place.
                TurnCount: null,

                // Read off this machine's own disk, which is the only kind of record
                // this reader can produce.
                Origin: AgentSessionOrigin.Local), record, desktop);
        }
    }

    /// <summary>
    /// The past sessions the caller chose: the most recent ones the cap leaves room for,
    /// and the open ones beside them. It is handed the deduped transcripts rather than
    /// finding them, because the caller needs the same set to answer a live session's
    /// turn count from — deduped before the cap and not after, so a session filed twice
    /// costs one place in the list rather than two. The choice is made before anything
    /// is opened: a transcript costs a file handle and a pass over the file, and a
    /// developer's profile holds hundreds.
    /// </summary>
    private async Task<List<AgentSession>> ReadHistoryAsync(
        IReadOnlyCollection<FileInfo> transcripts,
        ClaudeDesktopSessions desktop,
        bool opens,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sessions = new List<AgentSession>();

        foreach (var transcript in transcripts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Unopened, a transcript states nothing: an empty folder, so the title falls
            // back to the short id, and nulls for the rest — absent, not guessed.
            var facts = opens
                ? await ReadTranscriptAsync(transcript, now, cancellationToken).ConfigureAwait(false)
                : Unread;
            var (folderPath, branch, turns) = (facts.Folder, facts.Branch, facts.Turns);

            var id = Path.GetFileNameWithoutExtension(transcript.Name);

            sessions.Add(Stamped(WithWork(new AgentSession(
                Id: id,
                Kind: AgentSessionKind.Claude,
                EnvironmentId: _environmentId,
                Environment: _environment,
                Title: TitleOf(folderPath, id),
                WorkingFolder: folderPath,
                Repository: null,
                Branch: branch,
                StartedAt: new DateTimeOffset(transcript.CreationTimeUtc, TimeSpan.Zero),
                LastActivityAt: new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero),

                // A transcript with no live file beside it is over. Not Stalled:
                // stalled means still registered as running, and nothing here is.
                State: AgentSessionState.Finished,
                TurnCount: turns,
                Origin: AgentSessionOrigin.Local), facts), desktop.For(id), desktop));
        }

        return sessions;
    }

    /// <summary>The session with what its desktop record says — whether the desktop app
    /// archived it, the scheduled task it is a run of, the name its sidebar shows, the name
    /// of the session that started it — or as read where there is no record, all left
    /// null: unknown, never "not archived".</summary>
    private static AgentSession Stamped(AgentSession session, ClaudeDesktopSession? record, ClaudeDesktopSessions desktop) =>
        record is null
            ? session
            : session with
            {
                Archived = record.Archived,
                ScheduledTask = record.ScheduledTask,
                DesktopTitle = record.Title,
                DesktopSessionId = record.DesktopId,
                ParentDesktopTitle = desktop.ByDesktopId(record.SpawnedFrom)?.Title
            };

    /// <summary>The session with what its transcript says about its work. A pass that
    /// did not finish leaves the lists null — not read — rather than empty.</summary>
    private static AgentSession WithWork(AgentSession session, TranscriptFacts facts) =>
        session with
        {
            Entrypoint = facts.Entrypoint,
            PullRequests = facts.Turns is null && facts.PullRequests.Count == 0 && facts.ModelUsage.Count == 0 ? null : facts.PullRequests,
            ModelUsage = facts.Turns is null && facts.PullRequests.Count == 0 && facts.ModelUsage.Count == 0 ? null : facts.ModelUsage
        };

    /// <summary>
    /// What a transcript says about itself: the folder and branch from the first lines that
    /// state them, and how many human turns it holds; empty strings and a null count where it
    /// states none. One streamed pass answers all three, and is remembered per transcript; an
    /// interrupted pass answers null and is not remembered.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
    private Task<TranscriptFacts> ReadTranscriptAsync(
        FileInfo transcript,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        _remembered.ReadAsync(transcript, () => new ClaudeFactsFold(), now, cancellationToken);

    /// <summary>Epoch milliseconds, which is how the live file dates itself.</summary>
    private static DateTimeOffset? Started(JsonElement root) =>
        root.TryGetProperty("startedAt", out var value) && value.TryGetInt64(out var milliseconds)
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
            : null;

    /// <summary>
    /// The folder's leaf, which for this product's sessions is the worktree name and
    /// therefore the most recognisable thing about a session. The short id when
    /// there is no folder — never the whole id, which is 36 characters of nothing a
    /// reader can tell apart at a glance.
    /// </summary>
    private static string TitleOf(string folder, string id)
    {
        var leaf = string.IsNullOrWhiteSpace(folder)
            ? null
            : Path.GetFileName(folder.TrimEnd('\\', '/'));

        return string.IsNullOrWhiteSpace(leaf)
            ? id.Length > 8 ? id[..8] : id
            : leaf;
    }
}
