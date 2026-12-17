namespace Backlog.UI.Components.Data;

/// <summary>
/// One column of a <c>DataTable</c>: its heading, and any class the heading cell
/// should carry.
/// <para>
/// The class is on the column rather than only on the cells because a heading is
/// the one cell the caller does not write — the row template writes the
/// <c>td</c>s, the component writes the <c>th</c>s — so without this there is no
/// way to make a heading agree with the column under it.
/// </para>
/// </summary>
public sealed record DataTableColumn(string Header, string? CssClass = null);

/// <summary>
/// One section of a <c>DataTable</c>, rendered in the order given: sorting and grouping
/// are the caller's. <c>Name</c> is <c>null</c> for an ungrouped table, one nameless section.
/// <c>Key</c> identifies the section where two may share a name (two machines called the
/// same); <c>null</c> means the name is the key.
/// </summary>
public sealed record DataTableSection<TItem>(string? Name, IReadOnlyList<TItem> Items, string? Key = null);
