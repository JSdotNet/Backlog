using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.DevPc.Adapters.FileSystem;

/// <summary>
/// The machines this installation knows: this device, and every machine that has
/// sent this one a session record (local ADR 0085 §3).
/// </summary>
/// <remarks>
/// Rule: .devbook/domain/dev-pc-management/domain.invariants.md#invariant-a-machine-is-known-by-its-device-identity.
/// Here, not in the module, as it joins the kernel's device identity to Sessions' records. The rest
/// follow by name, then id, so the list does not reorder as sessions arrive.
/// </remarks>
public sealed class SessionMachineRegistry(IDeviceIdentitySource identity, IAgentSessionSource? sessions)
    : IMachineRegistry
{
    /// <summary>
    /// A machine is known by its device identity, never its name: a session record adds a
    /// machine only when its environment id is a <see cref="MachineId"/> the list does not
    /// hold yet, this device's included
    /// (<c>.devbook/domain/dev-pc-management/domain.invariants.md#machine-registry</c>,
    /// local ADR 0079). The Machine Registry has no aggregate class, so the rule sits here,
    /// where <see cref="GetMachinesAsync"/> enforces it.
    /// </summary>
    public static readonly Guard<(string? EnvironmentId, IReadOnlySet<MachineId> Listed)> MachineIsKnownByItsDeviceIdentity =
        Rule.Guard<(string? EnvironmentId, IReadOnlySet<MachineId> Listed)>(
            "dev-pc-management.machine-registry.machine-is-known-by-its-device-identity",
            record => MachineId.TryParse(record.EnvironmentId, out var id) && !record.Listed.Contains(id),
            record => $"'{record.EnvironmentId}' is no device identity, or names a machine already listed.");

    public Machine Current => Machine.FromDevice(identity.Current);

    public async Task<IReadOnlyList<Machine>> GetMachinesAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        var local = Current;

        if (sessions is null) return [local];

        AgentSessionCatalog catalog;

        try
        {
            catalog = await sessions
                .GetSessionsAsync(AgentSessionQuery.Since(since), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The reader closing the screen, not a source failing. Let it travel.
            throw;
        }
        catch (Exception)
        {
            // Narrower rather than empty: whoever reads the records for figures reports
            // the failure with its reason, and losing this device here would take the
            // reader's own machine off the list over a fault they are already told of.
            return [local];
        }

        var seen = new HashSet<MachineId> { local.Id };
        var replicated = new List<Machine>();

        foreach (var session in catalog.Sessions)
        {
            if (MachineIsKnownByItsDeviceIdentity.Check((session.EnvironmentId, seen))
                && MachineId.TryParse(session.EnvironmentId, out var id))
            {
                seen.Add(id);
                replicated.Add(new Machine(id, Named(session, id)));
            }
        }

        return
        [
            local,
            .. replicated
                .OrderBy(machine => machine.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(machine => machine.Id.ToString(), StringComparer.Ordinal)
        ];
    }

    /// <summary>The machine's own name, or its id where the record arrived without
    /// one: a machine nobody can tell from the next is no use on a list.</summary>
    private static string Named(AgentSession session, MachineId id) =>
        string.IsNullOrWhiteSpace(session.Environment) ? id.ToString() : session.Environment;
}
