namespace Backlog.UI.Components.Diagrams.C4;

/// <summary>Which reading of a component's code the Code level draws.</summary>
public enum C4CodeLensKind
{
    /// <summary>One tab per aggregate root, then the value objects aggregates share,
    /// then the domain types no root holds.</summary>
    Domain,

    /// <summary>The public types outside the domain, one tab per namespace.</summary>
    Application,

    /// <summary>Every type and every use, as the level was drawn before the
    /// lenses.</summary>
    Everything
}

/// <summary>How much of each type the Code level draws, the same for every lens.</summary>
public enum C4CodeDetail
{
    /// <summary>The stereotype and the name, no members.</summary>
    Names,

    /// <summary>The public members.</summary>
    Public,

    /// <summary>Every member, and the private and nested types too.</summary>
    All
}

/// <summary>One tab of a lens: the types it draws and the uses drawn between them as
/// arrows.</summary>
/// <param name="Id">Stable for the tab across a change of detail: <c>root:</c> and the
/// root's id, <c>shared</c>, <c>unowned</c>, <c>ns:</c> and the namespace,
/// <c>everything</c>.</param>
/// <param name="Title">What the tab says: the root's name, Shared, Unowned, or the
/// namespace less the part every namespace of the component shares.</param>
/// <param name="Types">The types drawn, in the level's order.</param>
/// <param name="Uses">The uses drawn as arrows, in the level's order.</param>
public sealed record C4CodeTab(string Id, string Title, IReadOnlyList<C4CodeTabType> Types, IReadOnlyList<C4CodeUse> Uses)
{
    private readonly string? _fullTitle;

    /// <summary>The title in full, for the tooltip and a screen reader: a namespace
    /// tab's whole namespace. <see cref="Title"/> where nothing was cut.</summary>
    public string FullTitle
    {
        get => _fullTitle ?? Title;
        init => _fullTitle = value;
    }
}

/// <summary>One type as a tab draws it.</summary>
/// <param name="Stub">Whether it is drawn by name alone: a type another tab owns,
/// shown where this tab's types hold it.</param>
/// <param name="Referenced">The names of the types of the level it uses without an
/// arrow in this tab, each once, in the level's order: what its badge counts and its
/// tooltip lists. Empty for a stub, and in the Everything lens, which draws every
/// use.</param>
public sealed record C4CodeTabType(C4CodeType Type, bool Stub, IReadOnlyList<string> Referenced);

/// <summary>
/// Groups a component's Code level into the tabs a lens offers (local ADR 0046 §3), so
/// the level opens on something readable rather than every type and every use.
/// <para>
/// <b>Domain.</b> A root is a type its base list marks as one; its aggregate is the root
/// and what it holds — through fields, properties and positional parameters, never
/// another use — without crossing into another root. A type two aggregates reach is
/// Shared's; a marked type no root reaches is Unowned's. Another root, or a Shared type,
/// held from a tab is drawn there as a stub.
/// </para>
/// <para>
/// <b>Application.</b> The types the Domain lens does not draw, a tab per namespace; a
/// use of a type in another namespace is on the badge, as any use not drawn is.
/// </para>
/// <para>
/// In both, only inheriting and holding are arrows, and never into an enum; what else a
/// type uses is counted on its badge. Below <see cref="C4CodeDetail.All"/> a type that is
/// not public, or is nested, is not drawn. Everything draws every type the detail shows
/// and every use between them.
/// </para>
/// </summary>
public static class C4CodeLens
{
    /// <summary>The lens the level opens on: Domain when any type is marked as part of
    /// a domain model, else Application. Never Everything, which is asked for.</summary>
    public static C4CodeLensKind DefaultLens(C4CodeLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);

        return level.Types.Any(type => type.Role != C4CodeRole.None) ? C4CodeLensKind.Domain : C4CodeLensKind.Application;
    }

    /// <summary>The tabs <paramref name="lens"/> offers at <paramref name="detail"/>; none
    /// for a level with no types, and no tab with nothing to draw.</summary>
    public static IReadOnlyList<C4CodeTab> Tabs(C4CodeLevel level, C4CodeLensKind lens, C4CodeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(level);

        var model = new Model(level, detail);
        if (model.Types.Count == 0) return [];

        return lens switch
        {
            C4CodeLensKind.Domain => Domain(model),
            C4CodeLensKind.Application => Application(model),
            _ => Everything(model)
        };
    }

    private static List<C4CodeTab> Domain(Model model)
    {
        var domain = model.DomainModel();
        var tabs = new List<C4CodeTab>();

        // A name two roots share says nothing on a tab: both are qualified with their namespace.
        var repeated = domain.Roots
            .GroupBy(root => model.Types[root].Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var root in domain.Roots)
        {
            var owned = new HashSet<string>(domain.Reach[root].Where(id => !domain.Shared.Contains(id)), StringComparer.Ordinal) { root };
            var stubs = model.HeldFrom(owned).Where(id => domain.Roots.Contains(id) || domain.Shared.Contains(id));
            tabs.AddIfAny(Tab(model, "root:" + root, RootTitle(model.Types[root], repeated), owned, stubs));
        }

        tabs.AddIfAny(Tab(model, "shared", "Shared", domain.Shared,
            model.HeldFrom(domain.Shared).Where(domain.Roots.Contains)));

        tabs.AddIfAny(Tab(model, "unowned", "Unowned", domain.Unowned,
            model.HeldFrom(domain.Unowned).Where(id => domain.Roots.Contains(id) || domain.Owned.Contains(id))));

        return tabs;
    }

    private const string GlobalNamespace = "global namespace";

    private static List<C4CodeTab> Application(Model model)
    {
        var domain = model.DomainModel().All;
        var byNamespace = model.Order
            .Where(id => !domain.Contains(id) && model.Shown(id))
            .GroupBy(id => model.Types[id].Namespace, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();

        var shared = SharedNamespace(byNamespace.Select(group => group.Key).ToList());
        var tabs = new List<C4CodeTab>();
        foreach (var group in byNamespace)
        {
            var full = group.Key.Length == 0 ? GlobalNamespace : group.Key;
            var title = shared.Length == 0 ? full : group.Key[(shared.Length + 1)..];
            if (Tab(model, "ns:" + group.Key, title, group.ToHashSet(StringComparer.Ordinal), []) is { } tab)
            {
                tabs.Add(tab with { FullTitle = full });
            }
        }

        return tabs;
    }

    /// <summary>The leading namespace every one of <paramref name="namespaces"/> sits
    /// under, whole segments only, and never one of them itself, so every title keeps
    /// at least its last segment; empty when they share none.</summary>
    private static string SharedNamespace(IReadOnlyList<string> namespaces)
    {
        if (namespaces.Count == 0 || namespaces.Any(name => name.Length == 0)) return string.Empty;

        var segments = namespaces.Select(name => name.Split('.')).ToList();
        var length = segments.Min(parts => parts.Length);
        var common = 0;
        while (common < length && segments.All(parts => string.Equals(parts[common], segments[0][common], StringComparison.Ordinal)))
        {
            common++;
        }

        // A namespace that is the shared one would be titled by nothing.
        if (segments.Any(parts => parts.Length == common)) common--;

        return common <= 0 ? string.Empty : string.Join('.', segments[0].Take(common));
    }

    private static List<C4CodeTab> Everything(Model model)
    {
        var drawn = model.Types.Keys.Where(model.Shown).ToHashSet(StringComparer.Ordinal);
        var types = model.Order.Where(drawn.Contains).Select(id => new C4CodeTabType(model.Types[id], Stub: false, [])).ToList();
        var uses = model.Uses.Where(use => drawn.Contains(use.From) && drawn.Contains(use.To)).ToList();

        return types.Count == 0 ? [] : [new C4CodeTab("everything", "Everything", types, uses)];
    }

    private static string RootTitle(C4CodeType root, IReadOnlySet<string> repeated) =>
        !repeated.Contains(root.Name) || root.Namespace.Length == 0 ? root.Name : $"{root.Namespace}.{root.Name}";

    /// <summary>A tab drawing <paramref name="full"/> in full and <paramref name="stubs"/>
    /// by name, each as far as the detail shows it; null when it draws nothing.</summary>
    private static C4CodeTab? Tab(
        Model model,
        string id,
        string title,
        IReadOnlySet<string> full,
        IEnumerable<string> stubs)
    {
        var drawnFull = full.Where(model.Shown).ToHashSet(StringComparer.Ordinal);
        if (drawnFull.Count == 0) return null;

        var drawnStubs = stubs.Where(stub => model.Shown(stub) && !drawnFull.Contains(stub)).ToHashSet(StringComparer.Ordinal);

        var uses = model.Uses
            .Where(use => use.Kind is C4CodeUseKind.Inherits or C4CodeUseKind.Holds
                && drawnFull.Contains(use.From)
                && (drawnFull.Contains(use.To) || drawnStubs.Contains(use.To))
                && !model.Types[use.To].IsEnum)
            .ToList();
        var arrows = uses.Select(use => (use.From, use.To)).ToHashSet();

        var types = new List<C4CodeTabType>();
        foreach (var typeId in model.Order)
        {
            var type = model.Types[typeId];
            if (drawnFull.Contains(typeId))
            {
                // Only what the detail draws: a badge never names a type the reader cannot find.
                var targets = model.Targets[typeId].ToHashSet(StringComparer.Ordinal);
                var referenced = model.Order
                    .Where(to => targets.Contains(to) && model.Shown(to) && !arrows.Contains((typeId, to)))
                    .Select(to => model.Types[to].Name)
                    .ToList();
                types.Add(new C4CodeTabType(type, Stub: false, referenced));
            }
            else if (drawnStubs.Contains(typeId))
            {
                types.Add(new C4CodeTabType(type, Stub: true, []));
            }
        }

        return new C4CodeTab(id, title, types, uses);
    }

    private static void AddIfAny(this List<C4CodeTab> tabs, C4CodeTab? tab)
    {
        if (tab is not null) tabs.Add(tab);
    }

    /// <summary>The level's types by id, the first of a repeated id kept, and its uses
    /// between two of them, a type's use of itself left out.</summary>
    private sealed class Model
    {
        private readonly C4CodeDetail _detail;

        public Model(C4CodeLevel level, C4CodeDetail detail)
        {
            _detail = detail;
            foreach (var type in level.Types)
            {
                if (Types.TryAdd(type.Id, type)) Order.Add(type.Id);
            }

            Uses = [.. level.Uses.Where(use => use.From != use.To && Types.ContainsKey(use.From) && Types.ContainsKey(use.To))];
            Targets = Uses.ToLookup(use => use.From, use => use.To, StringComparer.Ordinal);
            _holds = Uses.Where(use => use.Kind == C4CodeUseKind.Holds).ToLookup(use => use.From, use => use.To, StringComparer.Ordinal);
        }

        private readonly ILookup<string, string> _holds;

        /// <summary>What each type uses, in any way, by the type's id.</summary>
        public ILookup<string, string> Targets { get; }

        public Dictionary<string, C4CodeType> Types { get; } = new(StringComparer.Ordinal);

        public List<string> Order { get; } = [];

        public List<C4CodeUse> Uses { get; }

        public bool Shown(string id) =>
            _detail == C4CodeDetail.All || Types[id] is { IsPublic: true, IsNested: false };

        public IEnumerable<string> Held(string from) => _holds[from];

        /// <summary>What the types of <paramref name="from"/> that are drawn hold
        /// outside it.</summary>
        public IEnumerable<string> HeldFrom(IReadOnlySet<string> from) =>
            from.Where(Shown).SelectMany(Held).Where(to => !from.Contains(to)).Distinct(StringComparer.Ordinal);

        /// <summary>What <paramref name="start"/> holds, directly or through what it
        /// holds, never entering a root nor a type of <paramref name="stop"/>.</summary>
        public HashSet<string> Reach(IEnumerable<string> start, IReadOnlySet<string> roots, IReadOnlySet<string> stop)
        {
            var reached = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Queue<string>(start);
            while (pending.TryDequeue(out var current))
            {
                foreach (var held in Held(current))
                {
                    if (roots.Contains(held) || stop.Contains(held) || !reached.Add(held)) continue;
                    pending.Enqueue(held);
                }
            }

            return reached;
        }

        public DomainTypes DomainModel()
        {
            var roots = Order.Where(id => Types[id].Role == C4CodeRole.Root).ToHashSet(StringComparer.Ordinal);
            var none = new HashSet<string>(StringComparer.Ordinal);
            var reach = roots.ToDictionary(root => root, root => Reach([root], roots, none), StringComparer.Ordinal);

            var owned = reach.Values.SelectMany(ids => ids).ToHashSet(StringComparer.Ordinal);
            var shared = owned.Where(id => reach.Values.Count(ids => ids.Contains(id)) > 1).ToHashSet(StringComparer.Ordinal);

            var seeds = Order.Where(id => Types[id].Role is C4CodeRole.Entity or C4CodeRole.ValueObject && !owned.Contains(id)).ToList();
            var unowned = Reach(seeds, roots, owned);
            unowned.UnionWith(seeds);

            return new DomainTypes([.. Order.Where(roots.Contains)], reach, owned, shared, unowned);
        }
    }

    /// <param name="Roots">The roots, in the level's order.</param>
    /// <param name="Reach">What each root's aggregate holds besides the root.</param>
    /// <param name="Owned">What any root's aggregate holds.</param>
    /// <param name="Shared">What two or more aggregates hold.</param>
    /// <param name="Unowned">The marked types no root reaches, and what they hold
    /// that no root does.</param>
    private sealed record DomainTypes(
        IReadOnlyList<string> Roots,
        IReadOnlyDictionary<string, HashSet<string>> Reach,
        IReadOnlySet<string> Owned,
        IReadOnlySet<string> Shared,
        IReadOnlySet<string> Unowned)
    {
        public HashSet<string> All
        {
            get
            {
                var all = new HashSet<string>(Roots, StringComparer.Ordinal);
                all.UnionWith(Owned);
                all.UnionWith(Unowned);
                return all;
            }
        }
    }
}
