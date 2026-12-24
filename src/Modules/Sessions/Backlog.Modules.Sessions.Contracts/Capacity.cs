namespace Backlog.Modules.Sessions.Contracts;

/// <summary>One of the four limits a <see cref="CapacityReading"/> is held against, in the
/// order <see cref="CapacityReading.HeldBy"/> names them (local ADR 0094 §13).</summary>
public enum CapacityLimit
{
    /// <summary>The loop's dispatched sessions working.</summary>
    Sessions,

    /// <summary>Plan usage, as a share of the weekly limit.</summary>
    Usage,

    /// <summary>This machine's CPU.</summary>
    Cpu,

    /// <summary>This machine's free memory.</summary>
    Memory
}

/// <summary>
/// The limits a loop starts no more sessions at (local ADR 0094 §13). Each can be
/// overridden with <c>with</c>.
/// </summary>
/// <param name="Sessions">Dispatched sessions working at once.</param>
/// <param name="UsagePercent">Plan usage, in percent of the weekly limit.</param>
/// <param name="CpuPercent">CPU busy, in percent.</param>
/// <param name="MinFreeGb">Free memory the machine keeps, in GB; held below it.</param>
public sealed record CapacityLimits(int Sessions, double UsagePercent, double CpuPercent, double MinFreeGb)
{
    /// <summary>Three sessions, 80 % usage, 80 % CPU and 4 GB free.</summary>
    public static CapacityLimits Default { get; } = new(3, 80, 80, 4);

    /// <summary>The limits given, each one left null at its <see cref="Default"/>: what a
    /// loop sends with its check-in, and what a stored check-in reads back.</summary>
    public static CapacityLimits OrDefault(int? sessions, double? usagePercent, double? cpuPercent, double? minFreeGb) =>
        new(
            sessions ?? Default.Sessions,
            usagePercent ?? Default.UsagePercent,
            cpuPercent ?? Default.CpuPercent,
            minFreeGb ?? Default.MinFreeGb);
}

/// <summary>This machine's CPU and free memory as one read found them. A figure the
/// machine could not give is null.</summary>
/// <param name="CpuPercent">CPU busy over the last 30 seconds, 0–100.</param>
/// <param name="FreeMemoryGb">Physical memory available, in GB (bytes / 1024³).</param>
public sealed record MachineLoad(double? CpuPercent, double? FreeMemoryGb)
{
    /// <summary>Neither figure read.</summary>
    public static MachineLoad Unavailable { get; } = new(null, null);
}

/// <summary>
/// PORT — this machine's CPU and free memory. Only the desktop head registers one; a host
/// without one reads both figures unavailable.
/// </summary>
public interface IMachineLoad
{
    /// <summary>The load now. Never throws but for cancellation: a figure the machine
    /// cannot give is null.</summary>
    Task<MachineLoad> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Whose plan usage a capacity reading takes (local ADR 0094 §13).</summary>
/// <param name="Folder">The Claude folder of the account a dispatcher named; null when it named none.</param>
/// <param name="SessionId">The checking-in session, whose own account counts when no folder is named.</param>
public sealed record PlanUsageAccount(string? Folder, string? SessionId);

/// <summary>The weekly all-models percentage Claude last reported for an account.</summary>
/// <param name="Percent">Of the weekly limit, 0–100.</param>
/// <param name="ResetsAt">When that week ends; the percentage says nothing from then on.</param>
public sealed record PlanUsage(double Percent, DateTimeOffset ResetsAt);

/// <summary>
/// PORT — the weekly percentage Claude itself reports for an account. A host without one reads
/// plan usage unavailable.
/// </summary>
public interface IPlanUsageReader
{
    /// <summary>The last percentage reported for <paramref name="account"/>, its reset passed or
    /// not; null where none is found or readable. Never throws but for cancellation.</summary>
    Task<PlanUsage?> ReadAsync(PlanUsageAccount account, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a loop has room for (local ADR 0094 §13,
/// <c>.devbook/domain/sessions/domain.md#capacity-reading</c>): four figures, each beside
/// its limit. A null figure is unavailable and holds nothing back.
/// </summary>
/// <param name="WorkingSessions">The loop's dispatched sessions Running or Stalled, herdr's
/// working agents among them.</param>
/// <param name="PlanUsagePercent">The weekly percentage Claude reports for the account.</param>
/// <param name="CpuPercent">CPU busy, in percent.</param>
/// <param name="FreeMemoryGb">Free memory, in GB.</param>
/// <param name="Limits">The limits the figures are held against.</param>
public sealed record CapacityReading(
    int? WorkingSessions,
    double? PlanUsagePercent,
    double? CpuPercent,
    double? FreeMemoryGb,
    CapacityLimits Limits)
{
    /// <summary>Whether no limit is reached.</summary>
    public bool HasRoom => HeldBy().Count == 0;

    /// <summary>Every limit reached, in the order sessions, usage, CPU, memory — on the
    /// edges <c>capacity.ps1</c> used: at or over a limit, or below the free memory kept.</summary>
    public IReadOnlyList<CapacityLimit> HeldBy()
    {
        var held = new List<CapacityLimit>(4);

        if (WorkingSessions >= Limits.Sessions) held.Add(CapacityLimit.Sessions);
        if (PlanUsagePercent >= Limits.UsagePercent) held.Add(CapacityLimit.Usage);
        if (CpuPercent >= Limits.CpuPercent) held.Add(CapacityLimit.Cpu);
        if (FreeMemoryGb < Limits.MinFreeGb) held.Add(CapacityLimit.Memory);

        return held;
    }
}

/// <summary>
/// Works a <see cref="CapacityReading"/> out of what the stores answered, as a pure
/// function. Each input a host could not read is null, and leaves its figure unavailable.
/// </summary>
public static class CapacityReadings
{
    /// <summary>The reading over the given inputs.</summary>
    /// <param name="requests">Every session request; null when unreadable.</param>
    /// <param name="sessions">The sessions with Waiting already read in, as
    /// <see cref="IAgentSessionSource"/> answers them; null when unreadable.</param>
    /// <param name="planUsage">What Claude last reported for the account; null when nothing readable.</param>
    /// <param name="load">This machine's load; null when the host reads none.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="now">When the reading is taken; <paramref name="planUsage"/> counts only before its reset.</param>
    /// <param name="dispatcher">When given, only the requests this dispatcher claimed count.</param>
    public static CapacityReading Read(
        IReadOnlyList<SessionRequest>? requests,
        IReadOnlyList<AgentSession>? sessions,
        PlanUsage? planUsage,
        MachineLoad? load,
        CapacityLimits limits,
        DateTimeOffset now,
        string? dispatcher = null)
    {
        ArgumentNullException.ThrowIfNull(limits);

        return new(
            Working(requests, sessions, dispatcher),
            planUsage is not null && now < planUsage.ResetsAt ? planUsage.Percent : null,
            load?.CpuPercent,
            load?.FreeMemoryGb,
            limits);
    }

    /// <summary>The distinct sessions of Started or Linked requests that read Running or
    /// Stalled, or that a herdr terminal runs and herdr reports working. Waiting is read in
    /// upstream, so it is not counted here.
    /// <para>
    /// A desktop app session is matched on its desktop id, the id its dispatcher reports. A
    /// herdr agent is matched on its transcript id, the id it links itself with, and counts
    /// only while herdr says <see cref="HerdrAgentState.Working"/>: an idle herdr terminal
    /// stays open with its turn over, where the desktop app would have ended the process.
    /// </para></summary>
    private static int? Working(IReadOnlyList<SessionRequest>? requests, IReadOnlyList<AgentSession>? sessions, string? dispatcher)
    {
        if (requests is null || sessions is null) return null;

        var dispatched = requests
            .Where(request => request.State is SessionRequestState.Started or SessionRequestState.Linked)
            .Where(request => dispatcher is null || string.Equals(request.ClaimedBy, dispatcher, StringComparison.Ordinal))
            .Select(request => request.SessionId)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var desktop = sessions
            .Where(session => session.Herdr is null)
            .Where(session => session.State is AgentSessionState.Running or AgentSessionState.Stalled)
            .Select(session => session.DesktopSessionId);

        var herdr = sessions
            .Where(session => session.Herdr?.State is HerdrAgentState.Working)
            .Where(session => session.State is AgentSessionState.Running or AgentSessionState.Stalled)
            .Select(session => session.Id);

        return desktop
            .Concat(herdr)
            .OfType<string>()
            .Where(dispatched.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
    }
}

/// <summary>
/// PORT — measures a <see cref="CapacityReading"/> from this app's own stores, Claude's
/// reported plan usage and this machine's load.
/// </summary>
public interface ICapacityReader
{
    /// <summary>The reading now, against <paramref name="limits"/>. Never throws but for
    /// cancellation: a figure whose store is missing or fails reads unavailable.</summary>
    /// <param name="limits">The limits.</param>
    /// <param name="dispatcher">When given, only the sessions that dispatcher started count.</param>
    /// <param name="account">Whose plan usage counts; null leaves plan usage unavailable.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<CapacityReading> ReadAsync(CapacityLimits limits, string? dispatcher = null, PlanUsageAccount? account = null, CancellationToken cancellationToken = default);
}
