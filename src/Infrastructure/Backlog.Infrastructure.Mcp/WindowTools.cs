using System.ComponentModel;

using Backlog.SharedKernel;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// <c>open_window</c>, the tool that shows the person a registered surface: in a native
/// window of the desktop app (<c>target: "desktop"</c>), or as a web link to the page the
/// app serves on its loopback listener (<c>target: "web"</c>, which opens nothing). A
/// surface or query key the catalog does not offer is refused before anything is opened
/// or minted, and the refusal lists the ids it does offer.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10</remarks>
/// <param name="catalog">The surfaces on offer, and the query keys each accepts.</param>
/// <param name="host">What this host can open and link to.</param>
[McpServerToolType]
public sealed class WindowTools(ISurfaceCatalog catalog, ISurfaceWindowHost host)
{
    internal const string OpenWindow = "open_window";

    /// <summary>The two targets.</summary>
    internal const string Desktop = "desktop";
    internal const string Web = "web";

    /// <summary>The query keys of local ADR 0098 §9 the tool takes, in the order a link
    /// carries them.</summary>
    internal const string PlanKey = "plan";
    internal const string EntryKey = "entry";
    internal const string EventKey = "event";
    internal const string ChapterKey = "chapter";
    internal const string TabKey = "tab";
    internal const string ScopeKey = "scope";

    /// <summary>The <c>scope</c> that names the Brain rather than a repository.</summary>
    internal const string BrainScope = "brain";

    [McpServerTool(
        Name = OpenWindow,
        Title = "Open a surface in a window",
        ReadOnly = false,
        Idempotent = false,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Shows the person a Backlog surface — tasks, board, roadmap, devbook, brain, calendar, events, insights and the rest the app offers — on a plan, "
        + "an entry, an event, a chapter, a tab of the Devbook or of Insights, or a Brain note. The Brain, the Calendar, Events and Insights have one window each, which asking again brings forward. "
        + "With target \"web\" it opens nothing: it answers a link to the surface's page, valid "
        + "for one load within 10 minutes, for the person or a browser pane to open. Only with target \"desktop\" does "
        + "it open a window on the person's screen; use that only when the person asked for a window. Both answers "
        + "carry a backlog:// link that opens the surface in the installed app and stays valid, for a brief or a "
        + "digest. A web link's page stays open while it is used and asks for a new link after 8 idle hours. "
        + "A surface the app does not offer is refused with the ids it does.")]
    public async Task<WindowOpenedPayload> OpenAsync(
        [Description("The surface's id, such as tasks, board, roadmap, devbook, brain, calendar, events or insights.")]
        string surface,
        [Description("desktop to open a native window now, or web to get a link and open nothing.")]
        string target,
        [Description("Optional. A plan tag, with or without its +, to open the surface on that plan.")]
        string? plan = null,
        [Description("Optional. An entry id, to open that entry in its editor.")]
        string? entry = null,
        [Description("Optional, with events. An event's id, to open the Events window on that event.")]
        string? @event = null,
        [Description("Optional. With devbook, a chapter's path, repository-relative; with brain, a note's path in the Brain.")]
        string? chapter = null,
        [Description("Optional. With devbook, instead of chapter, the id of a tab another part of the app adds to the Devbook, such as factory; with insights, the tab to show: overview, productivity, tasks, sessions, devbook or cost.")]
        string? tab = null,
        [Description("Optional, with devbook and chapter or tab. The repository, owner/name, that chapter or tab is read in. Left out, the window asks for one.")]
        string? scope = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        McpServer? server = null)
    {
        // An older id answers as the surface it opens now, its link included.
        var given = Given(plan, entry, @event, chapter, tab, scope);
        var request = catalog.Read(surface?.Trim() ?? string.Empty, given);
        var shown = Surface(request.SurfaceId);
        var kind = Target(target);
        // A key the older id added and this surface does not take is dropped, as a link drops
        // it; only a key the caller gave is refused.
        var query = Query(shown, request.Query
            .Where(pair => given.ContainsKey(pair.Key) || shown.QueryKeys?.Contains(pair.Key, StringComparer.Ordinal) == true)
            .ToDictionary(StringComparer.Ordinal));
        var backlogLink = SurfaceLink.Protocol(shown.Id, query);

        if (kind == Desktop)
        {
            // Awaited: the answer is what happened, never what was merely asked for.
            var opened = await host.TryOpenWindowAsync(shown.Id, query).ConfigureAwait(false);

            return new WindowOpenedPayload(
                shown.Id,
                Desktop,
                opened,
                Url: null,
                backlogLink,
                opened
                    ? shown.Window.Single ? $"{shown.Title} is open in its window." : $"Opened {shown.Title} in a new window."
                    : $"No window was opened for {shown.Title}: this host has no native window to open, or the window could not be built. Ask again with target \"web\" for a link.");
        }

        var link = host.WebLink(shown.Id, query, Caller(server?.ClientInfo));

        return new WindowOpenedPayload(
            shown.Id,
            Web,
            Opened: false,
            link?.AbsoluteUri,
            backlogLink,
            link is null
                ? $"No web page is served now: the app's listener is not listening, so no link was made for {shown.Title}."
                : $"The link opens {shown.Title} once, within 10 minutes. Nothing was opened.");
    }

    /// <summary>The caller a minted link is logged for (local ADR 0093 §11).</summary>
    internal const string UnnamedCaller = "MCP client";

    /// <summary>The longest caller the log records.</summary>
    private const int CallerLength = 120;

    /// <summary>
    /// Who asked for a link, as the log records it: the MCP client's name and version
    /// as its <c>initialize</c> gave them, or <see cref="UnnamedCaller"/> when it gave
    /// none. Until the token broker of local ADR 0093 §10 names an agent's grant, the
    /// client's own word is all there is, so it is a label, never an identity; control
    /// characters are dropped and the length is capped, so a client cannot write lines
    /// of its own into the log.
    /// </summary>
    internal static string Caller(Implementation? client)
    {
        var named = string.Join(' ', new[] { client?.Name, client?.Version }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
        var clean = new string([.. named.Where(character => !char.IsControl(character) && !IsLineBreak(character))]).Trim();

        if (clean.Length == 0) return UnnamedCaller;
        return clean.Length <= CallerLength ? clean : clean[..CallerLength];
    }

    /// <summary>The line and paragraph separators, which are no control characters but
    /// break a line in a log viewer all the same.</summary>
    private static bool IsLineBreak(char character) =>
        char.GetUnicodeCategory(character) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;

    /// <summary>The surface the catalog offers under <paramref name="id"/>, or the refusal
    /// that names the ids it does offer.</summary>
    private ShellSurface Surface(string id)
    {
        if (id.Length > 0 && catalog.TryGet(id, out var surface)) return surface;

        var offered = catalog.Surfaces.Select(candidate => candidate.Id).ToList();

        throw McpFailure.From(Error.NotFound(
            "window.surface_not_available",
            $"The surface '{id}' is not available. Available: {(offered.Count == 0 ? "none" : string.Join(", ", offered))}."));
    }

    private static string Target(string? target) => target?.Trim().ToLowerInvariant() switch
    {
        Desktop => Desktop,
        Web => Web,
        _ => throw McpFailure.From(Error.Validation(
            "window.target_unknown",
            $"target must be \"{Desktop}\" or \"{Web}\"; it was '{target}'."))
    };

    /// <summary>The query as the caller gave it, a key left out where a blank or nothing was
    /// given.</summary>
    private static Dictionary<string, string> Given(string? plan, string? entry, string? @event, string? chapter, string? tab, string? scope)
    {
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in new[] { (PlanKey, plan), (EntryKey, entry), (EventKey, @event), (ChapterKey, chapter?.Replace('\\', '/')), (TabKey, tab), (ScopeKey, scope) })
        {
            if (!string.IsNullOrWhiteSpace(value)) given[key] = value.Trim();
        }

        return given;
    }

    /// <summary>The query a link carries, in local ADR 0098 §9's order, each key one the
    /// surface registered. A plan tag loses its <c>+</c>, which the surface reads either
    /// way, so one plan has one link.</summary>
    private static Dictionary<string, string> Query(
        ShellSurface surface,
        IReadOnlyDictionary<string, string> given)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal);

        var plan = given.GetValueOrDefault(PlanKey);
        var tag = plan?.Trim().TrimStart('+');
        if (plan is not null && string.IsNullOrWhiteSpace(tag))
        {
            throw McpFailure.From(Error.Validation(
                "window.plan_empty",
                $"plan must name a plan tag; '{plan.Trim()}' names none."));
        }

        Add(surface, query, PlanKey, tag);
        Add(surface, query, EntryKey, given.GetValueOrDefault(EntryKey));
        Add(surface, query, EventKey, given.GetValueOrDefault(EventKey));
        Add(surface, query, ChapterKey, given.GetValueOrDefault(ChapterKey));
        Add(surface, query, TabKey, given.GetValueOrDefault(TabKey));

        if (query.ContainsKey(ChapterKey) && query.ContainsKey(TabKey))
        {
            throw McpFailure.From(Error.Validation(
                "window.tab_with_chapter",
                "A window opens on a chapter or tab, not on both; give one of them."));
        }

        if (given.GetValueOrDefault(ScopeKey) is { } scope)
        {
            // Before the checks on its value: a surface that takes no scope says that.
            Accept(surface, ScopeKey);

            if (!query.ContainsKey(ChapterKey) && !query.ContainsKey(TabKey))
            {
                throw McpFailure.From(Error.Validation(
                    "window.scope_without_chapter",
                    "scope names where chapter or tab is read, so it is given with one of them or not at all."));
            }

            if (!IsScope(scope))
            {
                throw McpFailure.From(Error.Validation(
                    "window.scope_invalid",
                    $"scope must be a repository as owner/name, or {BrainScope}; it was '{scope}'."));
            }

            query[ScopeKey] = scope;
        }

        return query;
    }

    private static void Add(ShellSurface surface, Dictionary<string, string> query, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;

        Accept(surface, key);
        query[key] = value.Trim();
    }

    /// <summary>Refuses a <paramref name="key"/> the surface did not register.</summary>
    private static void Accept(ShellSurface surface, string key)
    {
        var accepted = surface.QueryKeys ?? [];
        if (!accepted.Contains(key, StringComparer.Ordinal))
        {
            throw McpFailure.From(Error.Validation(
                $"window.{key}_not_accepted",
                $"{surface.Title} does not take {key}. It takes: {(accepted.Count == 0 ? "nothing" : string.Join(", ", accepted))}."));
        }
    }

    private static bool IsScope(string scope)
    {
        if (string.Equals(scope, BrainScope, StringComparison.Ordinal)) return true;

        var parts = scope.Split('/');
        return parts.Length == 2 && parts.All(part => part.Length > 0 && !part.Any(char.IsWhiteSpace));
    }
}
