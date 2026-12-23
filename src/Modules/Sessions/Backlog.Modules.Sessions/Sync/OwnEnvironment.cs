using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// Which of the held records are this machine's own, and the environment id they are
/// shown under.
/// <para>
/// The service stamps this machine's held records with its pairing id, not the
/// installation identity the local readers stamp; this maps the one onto the other so one
/// environment never reads as two, and leaves every other machine's id as it arrived.
/// </para>
/// </summary>
internal sealed class OwnEnvironment(IThisDevice? thisDevice, IDeviceIdentitySource? identity)
{
    /// <summary>The local identity for a record of this machine's, or null to keep
    /// the record's own machine id.</summary>
    public string? EnvironmentFor(SessionRecordEntry entry) =>
        identity is not null && thisDevice?.DeviceId is { } me && entry.MachineId == me
            ? identity.Current.Id.ToString()
            : null;
}
