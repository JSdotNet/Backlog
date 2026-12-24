using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Brings the plugins of one repository in line with the list: the ones that are on are installed
/// and updated, and the ones that are off are removed.</summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-repositorys-update-leaves-its-plugins-as-the-list-has-them</remarks>
public static class UpdateDevToolPlugins
{
    /// <summary>The request a repository's Update sends.</summary>
    /// <param name="Repository">The <see cref="DevToolPluginGroup.Name"/> of the group.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Repository);
}
