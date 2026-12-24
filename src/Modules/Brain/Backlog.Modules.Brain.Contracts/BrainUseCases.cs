namespace Backlog.Modules.Brain.Contracts;

/// <summary>What the Brain's use cases share.</summary>
public static class BrainUseCases
{
    /// <summary>Why a Brain command begins no unit of work.</summary>
    /// <remarks>Decision: local ADR 0086 §5.</remarks>
    public const string AFileNoTransactionHolds =
        "A Brain note is a file, which no transaction holds: the command writes it at once and answers what the write did.";
}
