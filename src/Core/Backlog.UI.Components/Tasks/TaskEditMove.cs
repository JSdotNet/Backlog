namespace Backlog.UI.Components.Tasks;

/// <summary>
/// A row has finished being edited and asks which one is next; the list answers, since a
/// row cannot see the rows around it.
/// </summary>
/// <remarks>Rule: .devbook/design/interaction-guidelines.md#task-rows (Repeated renaming).</remarks>
/// <param name="Id">The row the edit was in when the key was pressed, so one event is
/// enough to compute the answer.</param>
/// <param name="Forward">Down the list (Tab), or back up it (Shift+Tab).</param>
public sealed record TaskEditMove(string Id, bool Forward);
