namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>RecordTaskUsage</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RecordTaskUsageHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RecordTaskUsage
{
    /// <summary>
    /// Notes that an entry was actually used for something — copied into a prompt,
    /// handed to an agent. This is what makes the Insights context's
    /// <c>AIWorkLogged</c> signal possible (see <c>.devbook/domain/work/dependencies.md</c>), so it
    /// is recorded on the entry rather than left in a log nobody reads.
    /// </summary>
    public sealed record Command(Guid Id, string Action);
}
