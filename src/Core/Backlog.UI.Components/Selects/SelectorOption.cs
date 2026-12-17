namespace Backlog.UI.Components.Selects;

/// <param name="Value">The value committed when the option is picked.</param>
/// <param name="Label">What the option and its chip read as.</param>
/// <param name="Hint">An optional aside shown only in the open list, never on the
/// chip — where an option comes from, or what taking it will do. Null draws nothing.</param>
/// <param name="Group">The section this option belongs to in an open list, never drawn on
/// the chip; null puts it in no section. Sections come out in the order the options
/// arrive in; the control never sorts.</param>
public sealed record SelectorOption(string Value, string Label, string? Hint = null, string? Group = null);

