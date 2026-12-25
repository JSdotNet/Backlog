using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel;
using Backlog.Infrastructure.GitHub;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Answers "what knowledge is there to read for this scope?" from a repository
/// alias alone.
/// <para>
/// The shell needs that answer to decide whether the Devbook option is worth
/// offering at all, and it should not have to know that the answer comes from
/// repository devbook-folder settings. Asking Devbook a question is the
/// boundary; computing it in the shell was the leak.
/// </para>
/// </summary>
/// <param name="repositories">The configured repositories.</param>
/// <param name="folders">The devbook folders of each.</param>
/// <param name="features">The feature switches.</param>
/// <param name="supplied">The tabs other contexts supply; null for none. One whose id is
/// taken, by another of them or by a tab of the Devbook's own, is refused.</param>
public sealed class DevbookScope(
    GitHubSettingsStore repositories,
    IDevbookFolderSource folders,
    IAppFeatureSettings features,
    IEnumerable<DevbookSuppliedTab>? supplied = null)
{
    private readonly IReadOnlyList<DevbookSuppliedTab> _supplied = Checked(supplied);

    /// <summary>The alias of the repository the given one names, as configured rather than as
    /// it was spelled, or null when nothing is scoped. An alias that matches no configured
    /// repository is the same answer as no alias at all.</summary>
    public string? ConfiguredAlias(string? repositoryAlias) =>
        string.IsNullOrWhiteSpace(repositoryAlias) ? null : repositories.Current.Find(repositoryAlias)?.Alias;

    /// <summary>The devbook folders in play: the repository's when one is
    /// scoped, none otherwise — a devbook belongs to a repository. The port
    /// answers, so this context never learns where a snapshot is kept.</summary>
    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) =>
        folders.Folders(repositoryAlias);

    /// <summary>The sections that actually have something behind them, or none
    /// at all while nothing is scoped. That case is asked here rather than left
    /// to the catalog,
    /// because the catalog normalises whatever it is handed against the
    /// defaults, and "no folders" would come back as "every folder".</summary>
    public IReadOnlyList<DevbookArea> VisibleAreas(string? repositoryAlias)
    {
        var sections = Folders(repositoryAlias);

        // The repository's review folders after its sections, one tab each, named
        // by the path the registry lists (local ADR 0089 §4). They are no areas —
        // no outline, no conventions — but a tab is what the pane draws them as,
        // and they are listed independently of the sections, so a repository that
        // reads no section still has them.
        return
        [
            .. sections.Count == 0 ? [] : DevbookAreaCatalog.VisibleAreas(sections),
            .. folders.ReviewFolders(repositoryAlias).Select(path => new DevbookArea(DevbookTabKeys.ReviewTabKey(path), path))
        ];
    }

    /// <summary>The tabs other contexts supply for the repository, in their
    /// <see cref="DevbookSuppliedTab.Order"/>: those whose flag is on. Empty unless
    /// <paramref name="repositoryAlias"/> names a configured repository, so the Brain
    /// has none.</summary>
    public IReadOnlyList<DevbookSuppliedTab> SuppliedTabs(string? repositoryAlias) =>
        _supplied.Count == 0 || ConfiguredAlias(repositoryAlias) is null
            ? []
            : [.. _supplied.Where(tab => tab.FeatureKey is null || features.IsEnabled(tab.FeatureKey))];

    /// <summary>The supplied tab <paramref name="id"/> names, whether or not it is offered
    /// now; null for a tab of the Devbook's own.</summary>
    internal DevbookSuppliedTab? SuppliedTab(string id) =>
        _supplied.FirstOrDefault(tab => string.Equals(tab.Id, id, StringComparison.Ordinal));

    private static List<DevbookSuppliedTab> Checked(IEnumerable<DevbookSuppliedTab>? supplied)
    {
        var tabs = (supplied ?? []).OrderBy(tab => tab.Order).ToList();
        var taken = new HashSet<string>([.. DevbookAreaCatalog.Keys, DevbookQualityView.Key], StringComparer.OrdinalIgnoreCase);
        if (tabs.FirstOrDefault(tab => !taken.Add(tab.Id)) is { } refused)
        {
            throw new InvalidOperationException(
                $"The Devbook tab '{refused.Id}' is already taken. A tab id names one tab; supply it from one "
                + "context only, under an id no tab of the Devbook's own has.");
        }

        return tabs;
    }

    /// <summary>
    /// Whether the pane offers to search this devbook. A repository whose index was
    /// never generated still has the surface, which then says so in words.
    /// </summary>
    public bool SearchOffered => features.IsEnabled(DevbookFeatures.Search);

    /// <summary>
    /// Whether the pane offers the Brain (<c>.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</c>): always. The Brain is
    /// always in the scope, so unlike a repository it needs no
    /// folder behind it to be offered — a pane on a Brain with no folder yet is
    /// where the person is asked for one.
    /// </summary>
    public bool BrainOffered => true;

    /// <summary>
    /// Whether the Lobes atlas is offered
    /// (<c>.devbook/domain/brain/context.md#lobes-atlas</c>): its own switch is
    /// on. The shell's header
    /// and the pane's Atlas button both ask this one question.
    /// </summary>
    public bool LobesAtlasOffered => features.IsEnabled(DevbookFeatures.LobesAtlas);

    /// <summary>Every configured repository that has a devbook to read, in the
    /// registry's order — the devbook scopes the Lobes atlas offers.</summary>
    public IReadOnlyList<string> DevbookRepositoryAliases() =>
        [.. repositories.Current.Repositories
            .Where(repository => VisibleAreas(repository.Alias).Count > 0)
            .Select(repository => repository.Alias)];

    /// <summary>
    /// Whether a repository chapter offers Edit. Asked here, like
    /// <see cref="SearchOffered"/>, so the panels ask Devbook what to offer rather
    /// than reading a flag. The Brain does not ask: a note there is always
    /// editable.
    /// </summary>
    public bool EditOffered => features.IsEnabled(DevbookFeatures.Editing);

    /// <summary>Whether a devbook file and its chapters show the status they
    /// state, and the decision state beside it.</summary>
    public bool StatusShown => features.IsEnabled(DevbookFeatures.Status);

    /// <summary>Whether the Domain menu lists one Behaviour row per bounded context
    /// in place of its Features and Requirements rows, opening the Behaviour view
    /// (<c>.devbook/domain/devbook/context.md#behaviour-view</c>).</summary>
    public bool BehaviourViewOffered => features.IsEnabled(DevbookFeatures.BehaviourView);

    /// <summary>
    /// Raised when a feature switch changes, so a panel showing a chapter can
    /// redraw what <see cref="EditOffered"/> and <see cref="StatusShown"/> now
    /// answer without the pane being reopened.
    /// </summary>
    public event Action? SwitchesChanged
    {
        add => features.Changed += value;
        remove => features.Changed -= value;
    }

    /// <summary>
    /// <see cref="EditOffered"/> for a panel that resolved the scope optionally.
    /// <para>
    /// No scope means a host that composed none — the storybook, a test rendering
    /// a panel for an unrelated reason — and it gets Edit offered,
    /// so only the real catalog's default changes what a person sees. One rule,
    /// stated here, rather than a <c>?? true</c> each panel has to remember.
    /// </para>
    /// </summary>
    public static bool EditOfferedBy(DevbookScope? scope) => scope?.EditOffered ?? true;

    /// <summary><see cref="StatusShown"/> for a panel that resolved the scope
    /// optionally; no scope shows the status, for the reason
    /// <see cref="EditOfferedBy"/> gives.</summary>
    public static bool StatusShownBy(DevbookScope? scope) => scope?.StatusShown ?? true;

    /// <summary>
    /// The viewer switches as one panel holds them: what they answer now, and a
    /// subscription that tells the panel when either changes. A null
    /// <paramref name="scope"/> answers as <see cref="EditOfferedBy"/>;
    /// <paramref name="dispatch"/> is the component's <c>InvokeAsync</c>, since a switch
    /// flips on the settings screen's thread. Nothing is called once disposed.
    /// </summary>
    public static DevbookViewerSwitches Watch(DevbookScope? scope, Func<Func<Task>, Task> dispatch, Func<Task> onChanged) =>
        new(scope, dispatch, onChanged);

    /// <summary>The scope a host composed, or null — also where it registered the
    /// scope without the feature settings it reads, which a host drawing a view
    /// for some other reason may do. Null answers as <see cref="EditOfferedBy"/>
    /// and <see cref="StatusShownBy"/> say.</summary>
    public static DevbookScope? Optional(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.GetService(typeof(IAppFeatureSettings)) is null ? null : services.GetService(typeof(DevbookScope)) as DevbookScope;
    }
}

/// <summary>
/// One panel's hold on the viewer switches — see <see cref="DevbookScope.Watch"/>.
/// The panel states what it does when they change; subscribing, marshalling to
/// the renderer and standing down on dispose are written here once.
/// </summary>
public sealed class DevbookViewerSwitches : IDisposable
{
    private readonly DevbookScope? _scope;
    private readonly Func<Func<Task>, Task> _dispatch;
    private readonly Func<Task> _onChanged;
    private bool _disposed;

    internal DevbookViewerSwitches(DevbookScope? scope, Func<Func<Task>, Task> dispatch, Func<Task> onChanged)
    {
        _scope = scope;
        _dispatch = dispatch;
        _onChanged = onChanged;
        if (_scope is not null) _scope.SwitchesChanged += OnSwitchesChanged;
    }

    /// <summary>Whether Edit is offered on a repository chapter.</summary>
    public bool EditOffered => DevbookScope.EditOfferedBy(_scope);

    /// <summary>Whether a devbook file's and its chapters' status is shown.</summary>
    public bool StatusShown => DevbookScope.StatusShownBy(_scope);

    private void OnSwitchesChanged()
    {
        if (_disposed) return;

        _ = _dispatch(async () =>
        {
            if (!_disposed) await _onChanged();
        });
    }

    public void Dispose()
    {
        _disposed = true;
        if (_scope is not null) _scope.SwitchesChanged -= OnSwitchesChanged;
    }
}
