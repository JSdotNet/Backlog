using System.Diagnostics;
using System.Text.Json;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// Which machine this installation is, in its own file in the workspace's app-data folder
/// (<c>Backlog.Debug</c> in a Debug build, so it never carries the release identity); read
/// once, in the constructor. A file whose id is missing or not a Guid is regenerated. One
/// there but unreadable — held open, or freshly empty — is never overwritten: the store
/// retries for about two seconds, then runs on an identity it does not write down, unless
/// it is empty and older than <see cref="AbandonedEmptyAfter"/>, which is replaced.
/// <para>
/// <b>What a corrupt file costs.</b> A file whose id is missing or is not a Guid is
/// regenerated in place, which loses the old id. That is acceptable only while nothing
/// is paired to it: today a lost id means sessions read after this point are stamped
/// with a new machine, and nothing else. When ADR 0005's pairing lands, this branch has
/// to become a refusal that asks rather than a rewrite that decides — the sentence is
/// here so that change is made deliberately rather than discovered.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#device</remarks>
public sealed class DeviceIdentityStore : IDeviceIdentitySource
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>How long a host that finds the file there but unreadable keeps re-reading
    /// before giving up and running on an identity of its own. Two Debug hosts out of two
    /// worktrees can start in the same second; the winner holds the file exclusively while
    /// it writes, and a rename moves a new copy over the top, so a read can arrive while
    /// there is nothing to read through. Writing sixty bytes takes far less than this on
    /// an idle machine; the margin is for a busy one, and it is only ever spent while the
    /// file stays locked.</summary>
    internal static readonly TimeSpan DefaultAdoptionWindow = TimeSpan.FromSeconds(2);

    /// <summary>The pause between two looks inside the window: short enough that the id
    /// is adopted soon after the file comes free, long enough not to spin on it.</summary>
    private const int AdoptionPauseMilliseconds = 20;

    /// <summary>How long ago an empty file must have been last written before it counts
    /// as a first write that never finished rather than one still landing. A first write
    /// fills sixty bytes in milliseconds; a minute leaves room for any clock the file
    /// system keeps.</summary>
    internal static readonly TimeSpan AbandonedEmptyAfter = TimeSpan.FromMinutes(1);

    private readonly string _path;

    private readonly TimeSpan _adoptionWindow;

    /// <summary>What an empty file's age is measured against (app-defaults ADR 0005).</summary>
    private readonly TimeProvider _clock;

    /// <summary>The per-user location: <c>device.json</c> in the same app-data folder
    /// <see cref="WorkspaceSettingsStore"/> puts the workspace pointer in.</summary>
    public DeviceIdentityStore()
        : this(AppDataPaths.Head("device.json"))
    {
    }

    /// <summary>Names the file separately from the per-user location. Public rather
    /// than internal because it is the only way to give a test — or a harness running
    /// beside another — an identity that does not fight over the real per-user
    /// file.</summary>
    public DeviceIdentityStore(string path)
        : this(path, Environment.MachineName)
    {
    }

    /// <summary>The machine name injected as well, so the rename case can be asserted
    /// without renaming the machine the tests run on.</summary>
    public DeviceIdentityStore(string path, string machineName)
        : this(path, machineName, DefaultAdoptionWindow)
    {
    }

    /// <summary>The adoption window injected too, so the give-up branch can be asserted
    /// without a test spending the whole default window on it, and the clock, so an empty
    /// file's age can be asserted without back-dating it.</summary>
    internal DeviceIdentityStore(string path, string machineName, TimeSpan adoptionWindow, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(machineName);
        ArgumentOutOfRangeException.ThrowIfLessThan(adoptionWindow, TimeSpan.Zero);

        _path = path;
        _adoptionWindow = adoptionWindow;
        _clock = clock ?? TimeProvider.System;
        Current = Resolve(machineName);
    }

    /// <inheritdoc />
    public DeviceIdentity Current { get; }

    /// <summary>Where the identity is written. Shown nowhere yet; it exists for the
    /// same reason the sibling stores expose theirs — the pairing screen will have to
    /// be able to say which file it is talking about.</summary>
    public string SettingsPath => _path;

    private DeviceIdentity Resolve(string machineName)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var (outcome, stored) = Read();

            return outcome switch
            {
                ReadOutcome.Found => Adopt(stored, machineName),

                // Read through to the end and found nothing usable. See the class
                // remarks for what regenerating it costs.
                ReadOutcome.Unusable => Mint(machineName, overwrite: true),

                // Not readable rather than not usable — which on a shared app-data
                // folder usually means another host is holding it open while it writes
                // its own first copy. Wait for that copy rather than overwriting it.
                _ when File.Exists(_path) => AdoptTheWinner(machineName, Guid.NewGuid()),

                _ => Mint(machineName, overwrite: false)
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // An identity for this process only. The app opening matters more than the
            // identity being stable, and a host that cannot write its own app-data
            // folder has a larger problem than this file.
            return new DeviceIdentity(Guid.NewGuid(), machineName);
        }
    }

    /// <summary>
    /// The stored identity, with the name brought up to date when the machine has been
    /// renamed since it was written; the id never moves. The refresh catches its own
    /// write failures: one reaching <see cref="Resolve"/>'s catch would mint a new
    /// identity for a file just read perfectly well.
    /// </summary>
    private DeviceIdentity Adopt((Guid Id, string Name) stored, string machineName)
    {
        if (!string.Equals(stored.Name, machineName, StringComparison.Ordinal))
        {
            try
            {
                Write(stored.Id, machineName);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The display name is the only thing lost, and only until the next start.
            }
        }

        return new DeviceIdentity(stored.Id, machineName);
    }

    /// <summary>
    /// A new identity, written down.
    /// <para>
    /// The first write is <see cref="FileMode.CreateNew"/> rather than a plain write, and
    /// that is the cheapest honest guard against two hosts starting together: a Debug
    /// build and the web harness out of two worktrees share one app-data folder, and the
    /// second of them must adopt the first's id rather than overwrite it. Losing the
    /// race is not an error — it is how the loser finds out there is already an answer.
    /// </para>
    /// </summary>
    private DeviceIdentity Mint(string machineName, bool overwrite)
    {
        var minted = Guid.NewGuid();

        if (overwrite)
        {
            Write(minted, machineName);
            return new DeviceIdentity(minted, machineName);
        }

        try
        {
            using var stream = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, new StoredIdentity
            {
                Id = minted.ToString(),
                Name = machineName
            }, JsonOptions);

            return new DeviceIdentity(minted, machineName);
        }
        catch (IOException)
        {
            return AdoptTheWinner(machineName, minted);
        }
    }

    /// <summary>
    /// What the loser of the first-write race does: read what the winner wrote, and use
    /// that, looking again until the adoption window has passed on a monotonic clock —
    /// time rather than attempts, because a starved machine stretches the winner's write.
    /// If nothing readable arrives the process runs on its own minted identity.
    /// </summary>
    private DeviceIdentity AdoptTheWinner(string machineName, Guid minted)
    {
        var started = Stopwatch.GetTimestamp();

        while (true)
        {
            var (outcome, theirs) = Read();

            if (outcome is ReadOutcome.Found) return Adopt(theirs, machineName);

            // Checked after the look rather than before it, so even an empty window reads
            // once, and nothing sleeps once the window has already closed.
            if (Stopwatch.GetElapsedTime(started) >= _adoptionWindow) break;

            Thread.Sleep(AdoptionPauseMilliseconds);
        }

        return new DeviceIdentity(minted, machineName);
    }

    /// <summary>
    /// What reading the file produced. Three outcomes rather than a nullable identity,
    /// because "there is nothing here yet" and "there is something here and it is
    /// rubbish" call for opposite actions: the first mints and the second overwrites,
    /// and getting them the wrong way round is how one host stamps over another's id.
    /// </summary>
    private enum ReadOutcome
    {
        /// <summary>No file, or a file this process could not open right now.</summary>
        Unreadable,

        /// <summary>Read through to the end, and what was in it is not an identity.</summary>
        Unusable,

        Found
    }

    private (ReadOutcome Outcome, (Guid Id, string Name) Identity) Read()
    {
        try
        {
            if (!File.Exists(_path)) return (ReadOutcome.Unreadable, default);

            var text = File.ReadAllText(_path);

            // A file with nothing in it is not a file that says something wrong. It is a
            // write that has not landed or one that never finished, and the two call for
            // opposite actions: this one is waited for, not overwritten — unless it has
            // sat empty for so long that no write can still be landing in it.
            if (string.IsNullOrWhiteSpace(text))
            {
                return _clock.GetUtcNow().UtcDateTime - File.GetLastWriteTimeUtc(_path) > AbandonedEmptyAfter
                    ? (ReadOutcome.Unusable, default)
                    : (ReadOutcome.Unreadable, default);
            }

            var stored = JsonSerializer.Deserialize<StoredIdentity>(text, JsonOptions);

            if (stored is null) return (ReadOutcome.Unusable, default);

            return Guid.TryParse(stored.Id, out var id) && id != Guid.Empty
                ? (ReadOutcome.Found, (id, stored.Name ?? string.Empty))
                : (ReadOutcome.Unusable, default);
        }
        catch (JsonException)
        {
            return (ReadOutcome.Unusable, default);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (ReadOutcome.Unreadable, default);
        }
    }

    /// <summary>
    /// The file replaced whole, never emptied and refilled where a reader can see it:
    /// written to a sibling in the same folder and renamed over, so another host never
    /// reads an empty file and mints over a live identity.
    /// </summary>
    private void Write(Guid id, string machineName)
    {
        var temp = $"{_path}.{Guid.NewGuid():n}.tmp";

        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new StoredIdentity
            {
                Id = id.ToString(),
                Name = machineName
            }, JsonOptions));

            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            // A no-op once the move has landed, and the litter swept up when it has not.
            Discard(temp);
        }
    }

    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp file that will not delete is litter beside a correct identity, and
            // is not worth failing a start over.
        }
    }

    /// <summary>
    /// The file's shape. The id is held as a string rather than a <see cref="Guid"/>
    /// because a file somebody has hand-edited is a thing that happens, and a string
    /// that fails <see cref="Guid.TryParse"/> is a corrupt file this store can report on
    /// rather than a deserialization exception in a constructor.
    /// </summary>
    private sealed record StoredIdentity
    {
        public string? Id { get; init; }

        public string? Name { get; init; }
    }
}
