using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="FollowDevToolList.Command"/> over the tools port.</summary>
public sealed class FollowDevToolListHandler(IDevToolService tools) : ICommandHandler<FollowDevToolList.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(FollowDevToolList.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.FollowListAsync(command.Key, cancellationToken);
    }
}
