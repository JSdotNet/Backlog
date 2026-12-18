namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Which repositories the one-time devbook import has finished for on this device,
/// keyed by repository alias as every devbook store folds it. Marked only when the
/// import ran to the end, and never read again after; not replicated.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-the-default-branchs-states-are-imported-once</remarks>
public interface IDevbookImportLedger
{
    /// <summary>Whether the import has finished for this repository.</summary>
    bool HasImported(string repositoryAlias);

    /// <summary>Records that the import has finished for this repository.</summary>
    void MarkImported(string repositoryAlias, DateTimeOffset at);
}
