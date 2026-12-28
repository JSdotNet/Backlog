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
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// The sessions on this machine, both agents' as one list; a missing folder is no failure, an
/// unreadable one is named. Each session carries this device's identity and
/// <see cref="AgentSessionOrigin.Local"/>, the registered clone it lies in where there is one,
/// and what the desktop app's store and herdr say of it; either unreadable costs only its
/// stamps.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-one-unreadable-source-costs-only-its-own-sessions</remarks>
// Not a settings store: it reads files other tools write, so JsonFileStore<T> does not apply.
internal sealed class LocalAgentSessionSource : IAgentSessionSource
{
    /// <summary>
    /// The repository this product places a session in is held beside the repository the
    /// agent recorded, never written in its place, and is absent where no registered clone
    /// contains the session's folder (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>,
    /// local ADR 0079). The effect is <see cref="AgentSession.ResolvedRepository"/> stamped
    /// after the readers answered, leaving <see cref="AgentSession.Repository"/> as read.
    /// </summary>
    internal static readonly Effect AResolvedRepositorySitsBesideTheRecordedOne =
        Rule.Effect("sessions.session-log.a-resolved-repository-sits-beside-the-recorded-one");

    private readonly ClaudeSessionReader _claude;
    private readonly Func<IReadOnlyList<string>> _claudeFolders;
    private readonly CopilotSessionReader _copilot;
    private readonly ClaudeDesktopSessionReader? _desktop;
    private readonly HerdrSessionReader? _herdr;
    private readonly ISessionRepositoryResolver? _repositories;

    /// <summary>What a host composes: the two agents' own folders in the profile of
    /// whoever is signed in, the Claude desktop app's session store in that profile's
    /// roaming application data, this device's identity, the wall clock, and — when the
    /// host has one — the cache that spares the Claude reader a pass over every
    /// transcript it has already read. Off Windows the store's folder is not there,
    /// which the reader answers as no store.</summary>
    internal LocalAgentSessionSource(
        IDeviceIdentitySource identity,
        ITranscriptFactsCache? facts = null,
        ISessionRepositoryResolver? repositories = null)
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".copilot"),
            IdOf(identity),
            identity.Current.Name,
            TimeProvider.System,
            facts,
            repositories,
            desktopHome: Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Claude",
                "claude-code-sessions"),
            hc: HcProcess.Instance,
            claudeFolders: HerdrClaudeFolders.ForThisMachine(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")).Current)
    {
    }

    /// <summary>Every input named, so the mapping can be tested against fixture
    /// folders and a fixed clock rather than against whatever this machine happens
    /// to have been doing. No <paramref name="desktopHome"/> is no desktop store: every
    /// session's <see cref="AgentSession.Archived"/> stays null, and no <paramref name="hc"/>
    /// is no herdr: no session is stamped <see cref="AgentSession.Herdr"/>. No
    /// <paramref name="claudeFolders"/> is <paramref name="claudeHome"/> alone, and
    /// <paramref name="processStart"/> is <see cref="HerdrSessionReader"/>'s.</summary>
    internal LocalAgentSessionSource(
        string claudeHome,
        string copilotHome,
        string environmentId,
        string environment,
        TimeProvider clock,
        ITranscriptFactsCache? facts = null,
        ISessionRepositoryResolver? repositories = null,
        Func<string, Stream>? openTranscript = null,
        string? desktopHome = null,
        IHcCommand? hc = null,
        Func<IReadOnlyList<string>>? claudeFolders = null,
        Func<int, long?>? processStart = null)
    {
        _claudeFolders = claudeFolders ?? (() => [claudeHome]);
        _claude = new ClaudeSessionReader(claudeHome, environmentId, environment, clock, facts, openTranscript);
        _copilot = new CopilotSessionReader(copilotHome, environmentId, environment, clock);
        _desktop = desktopHome is null ? null : new ClaudeDesktopSessionReader(desktopHome, clock);
        _herdr = hc is null ? null : new HerdrSessionReader(hc, claudeHome, processStart);
        _repositories = repositories;
    }

    /// <summary>The device id as this contract carries identifiers: a string, in the
    /// Guid's plain lower-case "D" form. Formatted once here so every session written
    /// by this source spells it the same way — an Insights filter comparing ids
    /// ordinally cannot afford two spellings of one machine.</summary>
    private static string IdOf(IDeviceIdentitySource identity)
    {
        ArgumentNullException.ThrowIfNull(identity);

        return identity.Current.Id.ToString();
    }

    public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
        GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

    public async Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var sessions = new List<AgentSession>();
        var unreadable = new List<string>();
        var discovered = 0;
        var openBeyondCap = 0;
        var folders = _claudeFolders();
        var desktop = await ReadDesktopAsync(unreadable, cancellationToken).ConfigureAwait(false);
        var herdr = await ReadHerdrAsync(folders, unreadable, cancellationToken).ConfigureAwait(false);

        foreach (var reader in Readers(query, desktop, folders, cancellationToken))
        {
            var reading = await Collect(reader.Name, reader.Read, unreadable).ConfigureAwait(false);

            sessions.AddRange(reading.Sessions.Select(session => Placed(Herded(session, herdr))));
            discovered += reading.Discovered;
            openBeyondCap += reading.OpenBeyondCap;
        }

        return new AgentSessionCatalog(sessions, unreadable, discovered) { OpenBeyondCap = openBeyondCap };
    }

    /// <summary>
    /// The session with its resolved repository, or the session as read when there
    /// is no resolver or no clone contains its folder. The recorded repository is
    /// never consulted and never touched: whether the agent named one has no
    /// bearing on which clone the folder sits in, and a Copilot session gets both
    /// fields for the same reason a Claude session gets one.
    /// </summary>
    private AgentSession Placed(AgentSession session)
    {
        return AResolvedRepositorySitsBesideTheRecordedOne.Apply(session, _repositories?.RepositoryOf(session.WorkingFolder), static (answer, repository) =>
            repository is not null ? answer with { ResolvedRepository = repository } : answer);
    }

    /// <summary>
    /// The session as herdr sees it, where a herdr terminal runs it: stamped with the
    /// terminal and its state, and Running or Waiting while herdr says working or blocked.
    /// Idle leaves the state as read. Only a Claude session has the transcript id herdr's
    /// agents are keyed by.
    /// </summary>
    private static AgentSession Herded(AgentSession session, HerdrAgents herdr)
    {
        if (session.Kind is not AgentSessionKind.Claude || herdr.For(session.Id) is not { } agent) return session;

        var state = agent.State switch
        {
            HerdrAgentState.Working => AgentSessionState.Running,
            HerdrAgentState.Waiting => AgentSessionState.Waiting,
            _ => session.State
        };

        return session with { Herdr = agent, State = state };
    }

    /// <summary>
    /// herdr's agents, or none: none when no reader is composed or herdr is not on this
    /// machine, and none — with herdr named on the unreadable list — when <c>hc</c> answers
    /// with something that is not its JSON.
    /// </summary>
    private async Task<HerdrAgents> ReadHerdrAsync(IReadOnlyList<string> folders, List<string> unreadable, CancellationToken cancellationToken)
    {
        if (_herdr is null) return HerdrAgents.None;

        try
        {
            return await _herdr.ReadAsync(folders, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            unreadable.Add(HerdrSessionReader.Name);

            return HerdrAgents.None;
        }
    }

    /// <summary>
    /// The desktop app's store, or no records: none when no store is composed, and none
    /// — with the store named on the unreadable list — when its folders cannot be walked.
    /// The three caught types are <see cref="Collect"/>'s, for its reasons; a record the
    /// reader cannot parse costs only that record and never reaches here.
    /// </summary>
    private async Task<ClaudeDesktopSessions> ReadDesktopAsync(List<string> unreadable, CancellationToken cancellationToken)
    {
        if (_desktop is null) return ClaudeDesktopSessions.None;

        try
        {
            return await _desktop.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            unreadable.Add(ClaudeDesktopSessionReader.Name);

            return ClaudeDesktopSessions.None;
        }
    }

    private (string Name, Func<Task<SessionReading>> Read)[] Readers(
        AgentSessionQuery query,
        ClaudeDesktopSessions desktop,
        IReadOnlyList<string> claudeFolders,
        CancellationToken cancellationToken) =>
    [
        (ClaudeSessionReader.Name, () => _claude.ReadAsync(query, desktop, claudeFolders, cancellationToken)),
        (CopilotSessionReader.Name, () => _copilot.ReadAsync(query, cancellationToken))
    ];

    /// <summary>
    /// One reader's answer, or its name on the unreadable list.
    /// <para>
    /// The three caught types are the three ways reading somebody else's folder goes
    /// wrong: it is not there, it is not ours to read, or what is in it is not what
    /// was expected. Anything else is a fault in this code rather than a fact about
    /// the machine, and swallowing it here would hide it.
    /// </para>
    /// </summary>
    private static async Task<SessionReading> Collect(
        string name,
        Func<Task<SessionReading>> read,
        List<string> unreadable)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            unreadable.Add(name);

            return SessionReading.None;
        }
    }
}
