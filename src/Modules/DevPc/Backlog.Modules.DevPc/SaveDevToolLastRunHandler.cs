using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="SaveDevToolLastRun.Command"/> over the tools port.</summary>
public sealed class SaveDevToolLastRunHandler(IDevToolService tools) : ICommandHandler<SaveDevToolLastRun.Command>
{
    public Task Handle(SaveDevToolLastRun.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.SaveLastRunAsync(command.Run, cancellationToken);
    }
}
