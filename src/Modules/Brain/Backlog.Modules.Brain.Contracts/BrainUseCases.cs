namespace Backlog.Modules.Brain.Contracts;

/// <summary>What the Brain's use cases share.</summary>
public static class BrainUseCases
{
    /// <summary>Why a Brain command begins no unit of work of its own (local ADR 0086 §5): a note is a
    /// file. Sent alone, the command writes at once and answers what it wrote; sent from inside another
    /// command's unit of work, its note is written once that one commits, in order and tried again.</summary>
    public const string AFileNoTransactionHolds =
        "A Brain note is a file, which no transaction holds: written at once when the command is sent alone, and after the unit of work of the command that sent it commits, in order and tried again, otherwise.";
}
