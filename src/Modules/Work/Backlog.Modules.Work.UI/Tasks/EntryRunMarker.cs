namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The line every entry copied out of the app opens with, so that a paste of it
/// into an AI session is a runnable prompt rather than a title and some prose.
/// </summary>
/// <remarks>Feature: .devbook/domain/work/features.task.md#copy-as-a-runnable-paste.
/// The id is the stored one, never the local <c>id:</c> slug; the trailing colon makes
/// what follows read as the argument's content.</remarks>
public static class EntryRunMarker
{
    public static string Build(Guid id) =>
        $"/backlog-tools:run-plan-item entry `{id}`:";
}
