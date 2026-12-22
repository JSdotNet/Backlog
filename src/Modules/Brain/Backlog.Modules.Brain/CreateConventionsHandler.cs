using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="CreateConventions.Command"/> through <see cref="IBrainSetup"/>, at once
/// (<see cref="BrainNoteFiles.WriteNowAsync"/>), since the popover shows what it did.</summary>
/// <param name="setup">The Brain setup; null in a host without one.</param>
public sealed class CreateConventionsHandler(IBrainSetup? setup = null) : ICommandHandler<CreateConventions.Command, CreateConventions.Response>
{
    public async Task<CreateConventions.Response> Handle(CreateConventions.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (setup is null) return new CreateConventions.Response(BrainRefusals.NoBrainHere);

        var error = await BrainNoteFiles.WriteNowAsync(nameof(CreateConventions), setup.CreateConventionsAsync, cancellationToken).ConfigureAwait(false);
        return new CreateConventions.Response(error);
    }
}
