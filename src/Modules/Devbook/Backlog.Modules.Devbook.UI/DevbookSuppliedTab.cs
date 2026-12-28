using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A tab another context supplies to the pane: registered as a singleton, offered by
/// <see cref="DevbookScope.SuppliedTabs"/>, and drawn whole after the Devbook's own tabs, with
/// no chapter menu and no atlas. The pane never draws one on the Brain.
/// </summary>
/// <remarks>Decision: local ADR 0085 §3 and local ADR 0094 §23</remarks>
/// <param name="Id">The tab's key in the strip. Two tabs may not share one, nor may a tab take
/// a key of the Devbook's own.</param>
/// <param name="Title">The tab's name.</param>
/// <param name="Order">Its place among the supplied tabs only, lowest first.</param>
/// <param name="Component">What the tab draws. It is handed <see cref="RepositoryAliasParameter"/>
/// alone, fills the tab's height and scrolls itself, and lives only while its tab is on
/// screen: leaving the tab or changing the repository disposes it.</param>
/// <param name="Icon">The glyph before the title: a component taking <c>CssClass</c> and
/// <c>TestId</c>, as the library's icons do.</param>
/// <param name="FeatureKey">The flag the tab is offered behind; null offers it always.</param>
public sealed record DevbookSuppliedTab(
    string Id,
    string Title,
    int Order,
    Type Component,
    Type Icon,
    string? FeatureKey = null)
{
    /// <summary>The <see cref="ParameterAttribute"/> of <see cref="Component"/> the pane hands
    /// the repository it reads, as a <see cref="string"/>: the configured alias.</summary>
    public const string RepositoryAliasParameter = "RepositoryAlias";
}
