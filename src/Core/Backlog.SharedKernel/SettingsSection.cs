namespace Backlog.SharedKernel;

/// <summary>
/// A page of the settings screen that a module brings rather than the shell,
/// registered from the module's <c>.UI</c> project.
/// </summary>
/// <remarks>Rule: .devbook/design/settings-pages.md#registering-a-page</remarks>
/// <param name="Id">The page's id: its address, <c>settings/{Id}</c>, and its
/// key in the settings menu. Stable and
/// lower-case, and distinct from the shell's own page ids — <c>features</c>,
/// <c>ai</c>, <c>storage</c>, <c>accounts</c> and <c>repositories</c> — which
/// win a collision.</param>
/// <param name="Title">The page's label in the settings menu, and its headline
/// while the page supplies no sentence of its own.</param>
/// <param name="Order">Where the page sits among the registered sections of its
/// <paramref name="Group"/>, lowest first. Within a group, registered sections
/// always follow the shell's own pages.</param>
/// <param name="Component">The Razor component the page renders, with no
/// parameters: it takes what it needs from the container. One instance lives
/// from the page's first opening until the settings screen closes, so its state
/// survives a move to another page; switching the feature off disposes it.</param>
/// <param name="FeatureKey">A feature the page's settings belong to, or null for a
/// page that is always in use; while it is off the page shows its <c>Off</c> state
/// (.devbook/design/settings-pages.md#badges-and-the-off-state).</param>
/// <param name="Group">The group of the settings menu the page is listed under,
/// and the second half of its eyebrow — <c>Settings · AI</c>.</param>
/// <param name="CardTitles">The titles of the cards the page draws, in the order
/// it draws them, or null for a page that declares none
/// (.devbook/design/settings-pages.md#card-titles-and-search).</param>
/// <param name="BadgeSource">An <see cref="ISettingsBadgeSource"/> type registered
/// in the container that supplies the short value the menu draws on the right of
/// the page's name, or null for a page with none. While the page's feature is off
/// the menu draws <c>Off</c> instead.</param>
public sealed record SettingsSection(
    string Id,
    string Title,
    int Order,
    Type Component,
    string? FeatureKey = null,
    SettingsGroup Group = SettingsGroup.ProductAreas,
    IReadOnlyList<string>? CardTitles = null,
    Type? BadgeSource = null);
