using System.Runtime.CompilerServices;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// One session id as the app keys it, and where an answer to it goes.
/// </summary>
/// <param name="SessionId">The canonical id: the Claude Code transcript id, which the id
/// asked about resolves to when it is a Claude desktop app alias (<c>local_&lt;guid&gt;</c>)
/// the session list knows; otherwise the id as asked.</param>
/// <param name="DesktopSessionId">The Claude desktop app's id for the session while the
/// desktop app holds it open, or null.</param>
public sealed record SessionTarget(string SessionId, string? DesktopSessionId);

/// <summary>
/// Resolves the ids a session is known by. The Claude Code transcript id is the canonical
/// one: a session links itself and asks by it. A Claude desktop app id,
/// <c>local_&lt;guid&gt;</c>, stays accepted as an alias of the same session — a
/// dispatcher reports it, and links and deliveries stored before the transcript id was
/// canonical carry it — and resolves to the transcript id wherever the desktop app's
/// record names one.
/// <para>
/// Reads the session list once and keeps what it found for this instance's life — one wait
/// call, or one tool call — reading it again only for an id not looked up before. A session
/// the desktop app holds no record of, or archived, has no desktop target: a CLI session
/// gets its answer only through the hook or in the session (local ADR 0041 §3), and an
/// ended one has nobody to send it to.
/// </para>
/// </summary>
/// <param name="sessions">The session list; null when the host composed none, and then
/// every id is its own canonical id and no session has a desktop id.</param>
public sealed class DesktopSessionIds(IAgentSessionSource? sessions)
{
    /// <summary>
    /// A Claude desktop app id is stored as the transcript id its desktop record names, and
    /// one no record names yet is kept as given
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-request-queue</c>, local ADR
    /// 0079). The effect is that resolving, in <see cref="ResolveAsync"/>, which the link,
    /// request and delivery tools and the wait route resolve through.
    /// </summary>
    public static readonly Effect ASessionIsKeyedByItsTranscriptId =
        Rule.Effect("sessions.session-request-queue.a-session-is-keyed-by-its-transcript-id");

    private readonly Dictionary<string, SessionTarget> _found = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _aliasByCanonical = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where each of <paramref name="sessionIds"/> resolves: its canonical id and
    /// the desktop id an answer to it is sent to, keyed by the id as given.</summary>
    public async Task<IReadOnlyDictionary<string, SessionTarget>> ResolveAsync(
        IEnumerable<string> sessionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        var wanted = sessionIds.Distinct(StringComparer.Ordinal).ToList();
        var unknown = wanted.Where(id => !_found.ContainsKey(id)).ToList();

        if (unknown.Count > 0)
        {
            var cliByDesktop = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var openDesktopByCli = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (sessions is not null)
            {
                var catalog = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);

                foreach (var session in catalog.Sessions)
                {
                    if (session.DesktopSessionId is not { Length: > 0 } desktopId) continue;

                    cliByDesktop.TryAdd(desktopId, session.Id);
                    _aliasByCanonical.TryAdd(session.Id, desktopId);
                    if (session.Archived is not true) openDesktopByCli.TryAdd(session.Id, desktopId);
                }
            }

            foreach (var id in unknown)
            {
                var canonical = new StrongBox<string>(id);
                ASessionIsKeyedByItsTranscriptId.Apply(canonical, cliByDesktop, static (key, transcripts) =>
                {
                    if (key.Value is { } asked && transcripts.GetValueOrDefault(asked) is { } transcript) key.Value = transcript;
                });

                _found[id] = new SessionTarget(canonical.Value ?? id, openDesktopByCli.GetValueOrDefault(canonical.Value ?? id));
            }
        }

        return wanted.ToDictionary(id => id, id => _found[id], StringComparer.Ordinal);
    }

    /// <summary>The canonical id of <paramref name="sessionId"/>: the transcript id a desktop
    /// app alias resolves to, or the id itself.</summary>
    public async Task<string> CanonicalAsync(string sessionId, CancellationToken cancellationToken = default) =>
        (await ResolveAsync([sessionId], cancellationToken).ConfigureAwait(false))[sessionId].SessionId;

    /// <summary>Every id <paramref name="sessionId"/> is known by, the canonical id first,
    /// then its desktop app alias while the session list names one, then the id as given
    /// when it is neither. Each once.</summary>
    public async Task<IReadOnlyList<string>> AliasesAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var canonical = await CanonicalAsync(sessionId, cancellationToken).ConfigureAwait(false);

        return [.. new[] { canonical, _aliasByCanonical.GetValueOrDefault(canonical), sessionId }
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }
}

