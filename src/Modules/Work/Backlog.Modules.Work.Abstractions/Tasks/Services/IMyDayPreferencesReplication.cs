using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// The port the sync client hands the replicated My Day preferences to, and reads
/// them from (local ADR 0088 §2 and §9): one whole document, the later stamp winning, on
/// the terms the plan side's <c>IRoadmapReplication</c> keeps for the pace.
/// <para>
/// The client routes by kind and never looks inside. A head without the port — an
/// older desktop build — skips the document, and the phone, which only reads it, folds
/// it itself.
/// </para>
/// </summary>
public interface IMyDayPreferencesReplication
{
    /// <summary>
    /// Raised after the person changed the preferences on this device, so a sync loop can push
    /// them within seconds. Never for a copy <see cref="ApplyAsync"/> took — the screen hears that
    /// through <see cref="IMyDayPreferences.Changed"/> — so a pull is not pushed back. It may
    /// arrive on any thread.
    /// </summary>
    event Action? Changed;

    /// <summary>The document as this device holds it, or <c>null</c> when it was never
    /// saved here — so a device that never set the switch sends nothing, and never
    /// replaces another device's choice with the default.</summary>
    Task<MyDayPreferencesCopyDto?> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Offers a copy that arrived from another device. A later stamp is taken whole —
    /// the stored text replaced verbatim, keys this build does not know included, at
    /// the inbound stamp rather than this machine's clock. An equal stamp is an echo
    /// and an older one is refused; neither writes anything. A copy that does not read
    /// as the preferences document leaves the local one as it was.
    /// </summary>
    Task<ReplicaOutcome> ApplyAsync(
        MyDayPreferencesCopyDto inbound,
        CancellationToken cancellationToken = default);
}
