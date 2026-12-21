using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>IssuePairingCode</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class IssuePairingCode
{
    /// <summary>
    /// An already-paired device asks for a code to read out to the next one. The
    /// scope comes from the caller's token and is the only thing that decides which
    /// owner the new device joins — the command carries no owner id for a caller to
    /// state.
    /// </summary>
    public sealed record Command(OwnerScope Scope);

    /// <summary>
    /// Mints a code, stores its hash against the owner, and hands the plaintext
    /// back once. Ten minutes is short enough that a code left on a screen stops
    /// mattering by itself, and long enough to walk to the other device.
    /// </summary>
    public sealed class Handler(
        IPairingCodeStore codes,
        IPairingCodeGenerator generator,
        ICredentialHasher hasher,
        TimeProvider clock)
        : ICommandHandler<Command, Result<PairingCodeResponse>>
    {
        /// <summary>How long a code lives. Not configurable: it is a property of
        /// how the pairing gesture is meant to feel, not of a deployment.</summary>
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

        public async Task<Result<PairingCodeResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var code = generator.Next();
            var expiresAt = clock.GetUtcNow().Add(Lifetime);

            await codes.Add(
                new PairingCode(
                    hasher.Hash(PairingCodeFormat.Normalize(code)),
                    command.Scope.OwnerId,
                    command.Scope.DeviceId,
                    expiresAt),
                cancellationToken);

            return new PairingCodeResponse(code, expiresAt);
        }
    }
}
