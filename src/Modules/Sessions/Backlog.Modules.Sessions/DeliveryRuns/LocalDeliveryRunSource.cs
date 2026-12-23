using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.DeliveryRuns;

/// <summary>
/// The delivery runs on this machine: what the dashboard servers left in the profile
/// of whoever is signed in.
/// <para>
/// Knows the folder is <c>~/.claude</c> and hands it to <see cref="DeliveryRunReader"/>.
/// Stamps every run with this device's identity, as <see cref="LocalAgentSessionSource"/>
/// stamps sessions: a run file names no machine, and the machine filter reads it.
/// </para>
/// </summary>
internal sealed class LocalDeliveryRunSource : IDeliveryRunSource
{
    private readonly DeliveryRunReader _reader;

    /// <summary>What a host composes: the dashboards' folders under the signed-in
    /// profile, and this device's identity. Both dashboards write beside Claude's own
    /// files, which is why this is the Claude home and not a folder of its own.</summary>
    internal LocalDeliveryRunSource(IDeviceIdentitySource identity)
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
            IdOf(identity),
            identity.Current.Name)
    {
    }

    /// <summary>Every input named, so the reading can be tested against a fixture —
    /// the clock included, which is what a run file's write time is judged settled
    /// against.</summary>
    internal LocalDeliveryRunSource(string home, string environmentId, string environment, TimeProvider? clock = null)
    {
        _reader = new DeliveryRunReader(home, environmentId, environment, clock);
    }

    /// <summary>The Guid in its plain "D" form, spelled the way the session source
    /// spells it: a row that filters by environment compares these ordinally, and a
    /// run and a session on one machine must agree on the machine.</summary>
    private static string IdOf(IDeviceIdentitySource identity)
    {
        ArgumentNullException.ThrowIfNull(identity);

        return identity.Current.Id.ToString();
    }

    public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(cancellationToken);
}
