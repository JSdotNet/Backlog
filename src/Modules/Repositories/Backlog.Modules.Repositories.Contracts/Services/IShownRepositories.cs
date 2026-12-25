namespace Backlog.Modules.Repositories.Contracts.Services;

/// <summary>One repository a picker offers: the alias it goes by here, and its <c>owner/name</c>.</summary>
public sealed record ShownRepository(string Alias, string FullName);

/// <summary>
/// The repository registry as a repository picker reads it, fresh at each ask: what to offer,
/// why there is nothing to offer, and what a name refers to.
/// </summary>
/// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-pickers-and-the-scope-hide-an-archived-repository</remarks>
public interface IShownRepositories
{
    /// <summary>The repositories to offer, in the registry's order: the active ones, and the
    /// archived ones too while Show archived is on.</summary>
    IReadOnlyList<ShownRepository> Shown { get; }

    /// <summary>At least one repository is registered, archived ones included. False too while
    /// the registry cannot be read (<see cref="IsReadable"/>).</summary>
    bool IsConfigured { get; }

    /// <summary>False when the registry is there but could not be read, so an empty
    /// <see cref="Shown"/> does not mean that none is registered.</summary>
    bool IsReadable { get; }

    /// <summary>The alias of the registered repository <paramref name="name"/> refers to, whether
    /// it is shown or not; null when none answers to it. Takes an alias or an <c>owner/name</c>,
    /// a former one included.</summary>
    /// <remarks>Term: .devbook/domain/repositories/domain.md#rename-record</remarks>
    string? AliasOf(string? name);

    /// <summary>Raised after the registry or Show archived changed, on the thread that changed it.</summary>
    event Action? Changed;
}
