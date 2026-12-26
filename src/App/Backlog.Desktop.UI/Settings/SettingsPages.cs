using Backlog.Modules.Repositories.UI;
using Backlog.SharedKernel;
using Backlog.UI.Components.Settings;

// The component's published namespace, not the folder's: see the note at the top
// of Settings.razor for why the two must differ.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The Settings screen's own pages, described the way a module describes the pages
/// it registers, and the menu order over both.
/// <para>
/// The app-wide pages are drawn by the screen itself but listed here as
/// <see cref="SettingsSection"/> records, so the menu, the addresses and the search see one
/// list. A page whose cards depend on a feature declares them through <see cref="BuiltInAsDrawn"/>.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/design/settings-pages.md#card-titles-and-search</remarks>
public static class SettingsPages
{
    public const string Features = "features";

    public const string Ai = "ai";

    public const string Storage = "storage";

    /// <summary>The GitHub accounts page, Repositories' (<see cref="RepositoriesSettingsRegistration"/>).</summary>
    public const string Accounts = RepositoriesSettingsRegistration.AccountsPageId;

    /// <summary>The Repositories page, Repositories' own.</summary>
    public const string Repositories = RepositoriesSettingsRegistration.RepositoriesPageId;

    /// <summary>This machine's own MCP server: whether it listens, where, its port
    /// and its token. Offered whatever any feature says - the server is always on
    /// while the app runs, and a person whose client is refused needs this page
    /// most when nothing else is switched on.</summary>
    public const string McpServer = "mcp-server";

    /// <summary>The Events map's Azure Maps key (local ADR 0101 §9). A product area's
    /// page the shell draws, because the key's store is the adapter's; offered while
    /// Events is on in a host that composes the store.</summary>
    public const string Events = "events";

    /// <summary>The app-wide pages, in the order each group lists them. The
    /// <see cref="SettingsSection.Order"/> here is the page's place among the built-in
    /// pages of its group, which precede registered ones, except in Workspace, where it
    /// is merged with the registered pages' (<see cref="InMenuOrder"/>).</summary>
    public static IReadOnlyList<SettingsSection> BuiltIn { get; } =
    [
        new(Features, "Features", 0, typeof(FeaturesSettingsPage),
            Group: SettingsGroup.Workspace,
            CardTitles: [.. AppFeatures.Sections.Select(section => section.Title)]),
        new(Storage, "Storage & backup", 1, typeof(StorageSettingsPage),
            Group: SettingsGroup.Workspace,
            CardTitles: ["Where the backlog is stored", "Branch snapshot folder", "Backup", "Checkpoints", "Change history", "Brain"]),
        new(McpServer, "MCP server", 4, typeof(McpServerSettingsPage),
            Group: SettingsGroup.Workspace,
            CardTitles: [McpServerSettingsPage.EndpointCardTitle, McpServerSettingsPage.RegistrationCardTitle, McpServerSettingsPage.AgentsCardTitle, McpServerSettingsPage.RemoteConnectorCardTitle, McpServerSettingsPage.ActivityCardTitle, McpServerSettingsPage.BackgroundCardTitle]),
        new(Ai, "AI providers", 0, typeof(AiSettingsPage),
            Group: SettingsGroup.Ai,
            CardTitles: AiCardTitles(usageMetrics: true)),
        new(Events, "Events", 0, typeof(EventsSettingsPage),
            Group: SettingsGroup.ProductAreas,
            CardTitles: [EventsSettingsPage.AzureMapsCardTitle]),
    ];

    /// <summary>
    /// The app-wide pages as the screen offers them while <paramref name="isEnabled"/>
    /// says which features are on: <see cref="BuiltIn"/>, with each page declaring
    /// only the cards it draws under those features. The search and a card's address
    /// read these, so a card a switched-off feature leaves undrawn is never offered
    /// as a link to nothing. Only the AI page's cards depend on a feature.
    /// </summary>
    public static IReadOnlyList<SettingsSection> BuiltInAsDrawn(Func<string, bool> isEnabled) =>
    [
        .. BuiltIn.Select(page => page.Id == Ai
            ? page with { CardTitles = AiCardTitles(isEnabled(AppFeatures.UsageMetrics)) }
            : page)
    ];

    /// <summary>The cards the AI page draws, in its order: the two usage APIs while
    /// usage metrics are on. <see cref="BuiltIn"/> lists both - every card the page
    /// can draw.</summary>
    public static IReadOnlyList<string> AiCardTitles(bool usageMetrics) =>
        usageMetrics ? ["Claude usage API", "GitHub usage API"] : [];

    /// <summary>Whether <paramref name="id"/> names one of the app-wide pages, which
    /// win over a registered section that takes the same id.</summary>
    public static bool IsBuiltIn(string id) =>
        BuiltIn.Any(page => string.Equals(page.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The Workspace pages a module registers, by id, with the component that
    /// owns the id: a section another module registers under one of them is left out.</summary>
    /// <remarks>Rule: .devbook/design/settings-pages.md#addresses</remarks>
    private static readonly IReadOnlyDictionary<string, Type> ReservedModulePages =
        new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
        {
            [Repositories] = RepositoriesSettingsRegistration.RepositoriesPage.Component,
            [Accounts] = RepositoriesSettingsRegistration.AccountsPage.Component,
        };

    /// <summary>Whether the menu may offer the registered <paramref name="section"/>: not
    /// where it takes an app-wide page's id, nor a reserved id another page owns.</summary>
    public static bool IsOfferable(SettingsSection section) =>
        !IsBuiltIn(section.Id)
        && (!ReservedModulePages.TryGetValue(section.Id, out var owner) || owner == section.Component);

    /// <summary>A page's address, relative to the app's base.</summary>
    public static string Href(string id) => Address + "/" + id;

    /// <summary>The Settings screen's own address, the first segment of every page's.</summary>
    private const string Address = "settings";

    /// <summary>The address of the Settings screen that <paramref name="target"/> names,
    /// relative to <paramref name="baseUri"/> and with its query and fragment, or null where it
    /// names another page or another site.</summary>
    /// <param name="target">An absolute address, or one relative to the base.</param>
    public static string? AddressIn(string baseUri, string target)
    {
        var root = new Uri(baseUri);
        if (!Uri.TryCreate(root, target, out var asked) || !asked.AbsoluteUri.StartsWith(root.AbsoluteUri, StringComparison.Ordinal)) return null;

        var address = asked.AbsoluteUri[root.AbsoluteUri.Length..];
        var end = address.IndexOfAny(['/', '?', '#']);
        return string.Equals(end < 0 ? address : address[..end], Address, StringComparison.OrdinalIgnoreCase) ? address : null;
    }

    /// <summary>
    /// The page ids an older build gave out, each with the id the page has now, so a link
    /// or a card address saved by that build still opens the page.
    /// </summary>
    /// <remarks>Decision: local ADR 0085 §4</remarks>
    public static IReadOnlyDictionary<string, string> RetiredIds { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = "insights",
        };

    /// <summary>The id <paramref name="id"/> stands for now: a retired id as its
    /// successor, anything else as written.</summary>
    public static string CurrentId(string id) =>
        RetiredIds.TryGetValue(id, out var current) ? current : id;

    /// <summary>The group's label in the menu and in the eyebrow.</summary>
    public static string GroupLabel(SettingsGroup group) => group switch
    {
        SettingsGroup.Workspace => "Workspace",
        SettingsGroup.Ai => "AI",
        SettingsGroup.ProductAreas => "Product areas",
        _ => group.ToString(),
    };

    /// <summary>The eyebrow above a page's headline: <c>Settings · AI</c>.</summary>
    public static string Eyebrow(SettingsGroup group) => $"Settings · {GroupLabel(group)}";

    /// <summary>
    /// Every page the menu lists, in menu order: by group, and within a group the
    /// app-wide pages first, in <paramref name="builtIn"/>'s order, then the
    /// registered sections by their <see cref="SettingsSection.Order"/>. Workspace
    /// instead merges the two by <see cref="SettingsSection.Order"/>, the app-wide
    /// page first on a tie. A registered section <see cref="IsOfferable"/> refuses
    /// is left out.
    /// </summary>
    /// <remarks>Rule: .devbook/design/settings-pages.md#menu-groups</remarks>
    public static IReadOnlyList<SettingsSection> InMenuOrder(
        IEnumerable<SettingsSection> builtIn,
        IEnumerable<SettingsSection> registered)
    {
        var builtInPages = builtIn.ToList();
        var registeredPages = registered
            .Where(IsOfferable)
            .OrderBy(section => section.Order)
            .ThenBy(section => section.Id, StringComparer.Ordinal)
            .ToList();

        return
        [
            .. Enum.GetValues<SettingsGroup>().SelectMany(group => group == SettingsGroup.Workspace
                ? builtInPages.Where(page => page.Group == group).Select((page, index) => (Page: page, Registered: false, Index: index))
                    .Concat(registeredPages.Where(page => page.Group == group).Select((page, index) => (Page: page, Registered: true, Index: index)))
                    .OrderBy(entry => entry.Page.Order)
                    .ThenBy(entry => entry.Registered)
                    .ThenBy(entry => entry.Index)
                    .Select(entry => entry.Page)
                : builtInPages.Where(page => page.Group == group)
                    .Concat(registeredPages.Where(page => page.Group == group)))
        ];
    }

    /// <summary>The menu's groups over <paramref name="pages"/>, already in menu
    /// order, with <paramref name="currentId"/> marked as the page on screen and
    /// each page carrying the value <paramref name="badge"/> gives it, if any. A
    /// group with no page offered is left out.</summary>
    public static IReadOnlyList<(SettingsGroup Group, IReadOnlyList<SettingsMenuItem> Items)> Menu(
        IReadOnlyList<SettingsSection> pages,
        string currentId,
        Func<SettingsSection, string?>? badge = null) =>
        [
            .. pages
                .GroupBy(page => page.Group)
                .Select(group => (group.Key, (IReadOnlyList<SettingsMenuItem>)[
                    .. group.Select(page => new SettingsMenuItem(
                        page.Id,
                        page.Title,
                        Href(page.Id),
                        string.Equals(page.Id, currentId, StringComparison.Ordinal),
                        badge?.Invoke(page)))]))
        ];

    /// <summary>
    /// The pages a settings search keeps, in the order given: every page whose
    /// title or one of whose declared card titles holds <paramref name="text"/>,
    /// ignoring case, each with the card titles that hold it. Only titles are
    /// searched - never a field's label or what a page draws - so the search
    /// answers without rendering a page. Blank text keeps every page, with no
    /// cards. A page <paramref name="switchedOff"/> names is matched on its title
    /// alone: its feature is off, so it draws a note in place of its cards.
    /// </summary>
    public static IReadOnlyList<SettingsSearchMatch> Find(
        IReadOnlyList<SettingsSection> pages,
        string? text,
        Func<SettingsSection, bool>? switchedOff = null)
    {
        var query = text?.Trim();
        if (string.IsNullOrEmpty(query)) return [.. pages.Select(page => new SettingsSearchMatch(page, []))];

        bool Holds(string title) => title.Contains(query, StringComparison.OrdinalIgnoreCase);

        return
        [
            .. pages
                .Select(page => new SettingsSearchMatch(page, switchedOff?.Invoke(page) == true ? [] : [.. (page.CardTitles ?? []).Where(Holds)]))
                .Where(match => match.Cards.Count > 0 || Holds(match.Page.Title))
        ];
    }

    /// <summary>Whether <paramref name="text"/> is a search at all: blank is none.</summary>
    public static bool IsSearching(string? text) => !string.IsNullOrWhiteSpace(text);

    /// <summary>What the menu says in its place when a search keeps no page.</summary>
    public static string NoMatch(string text) => $"No setting matches \"{text.Trim()}\".";

    private const string CardFragmentPrefix = "card-";

    /// <summary>The fragment that names a card in a page's address: <c>card-</c>
    /// and the title in lower case, every run of other characters a hyphen -
    /// <c>card-storage-backup</c>.</summary>
    public static string CardFragment(string cardTitle)
    {
        var slug = new System.Text.StringBuilder(cardTitle.Length);
        foreach (var character in cardTitle.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character)) slug.Append(character);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }

        return CardFragmentPrefix + slug.ToString().TrimEnd('-');
    }

    /// <summary>A card's address: its page's, with the card named in the fragment.</summary>
    public static string CardHref(string pageId, string cardTitle) => Href(pageId) + "#" + CardFragment(cardTitle);

    /// <summary>The card of <paramref name="page"/> that <paramref name="fragment"/>
    /// names, or null where it names none of the cards the page declares.</summary>
    public static string? CardNamedBy(SettingsSection page, string? fragment)
    {
        var name = fragment?.TrimStart('#');
        if (string.IsNullOrEmpty(name) || !name.StartsWith(CardFragmentPrefix, StringComparison.Ordinal)) return null;

        return (page.CardTitles ?? []).FirstOrDefault(title => string.Equals(CardFragment(title), name, StringComparison.Ordinal));
    }
}

/// <summary>A page a settings search kept, and the titles of its cards that
/// matched - empty where only the page's own title did.</summary>
public sealed record SettingsSearchMatch(SettingsSection Page, IReadOnlyList<string> Cards);
