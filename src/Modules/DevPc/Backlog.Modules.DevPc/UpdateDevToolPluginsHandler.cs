using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="UpdateDevToolPlugins.Command"/> over the tools port.</summary>
public sealed class UpdateDevToolPluginsHandler(IDevToolService tools) : ICommandHandler<UpdateDevToolPlugins.Command, DevToolActionResult>
{
    public async Task<DevToolActionResult> Handle(UpdateDevToolPlugins.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var catalog = await tools.ListAsync(cancellationToken).ConfigureAwait(false);
        var group = DevToolPluginGroup.Of(catalog.Tools)
            .FirstOrDefault(candidate => candidate.Name.Equals(command.Repository, StringComparison.OrdinalIgnoreCase));

        return group is null
            ? DevToolActionResult.Failed($"{command.Repository} is no longer in the tool list.")
            : await DevToolUpdateAll.RunAsync(
                catalog,
                group.Outstanding,
                $"The plugins of {group.Name} already match the list.",
                tools.UpdateAsync,
                progress: null,
                cancellationToken).ConfigureAwait(false);
    }
}
