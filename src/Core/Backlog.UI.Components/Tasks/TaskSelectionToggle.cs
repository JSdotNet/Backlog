namespace Backlog.UI.Components.Tasks;

/// <summary>
/// A row's selection box having been pressed: which row, what it now reads as, and
/// whether the reader asked for a range. The list turns it into a set, since a row
/// cannot see the rows around it.
/// </summary>
/// <param name="Id">The row whose box was pressed.</param>
/// <param name="Selected">True for picked, false for given back: the state rather than a
/// toggle, so a range is written as one value.</param>
/// <param name="Range">The reader held Shift; which rows that spans is the list's to work out.</param>
public readonly record struct TaskSelectionToggle(string Id, bool Selected, bool Range);
