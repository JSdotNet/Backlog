namespace Backlog.Modules.Brain;

/// <summary>
/// The words the Brain refuses in, shared by its rules here and the adapters that
/// answer its ports: the routing and pickup refuse with the same sentence the
/// folder source and the link writer do.
/// </summary>
public static class BrainRefusals
{
    /// <summary>What a Brain action answers while no Brain folder is set.</summary>
    public const string NoBrainFolder = "Pick a folder for your Brain in Settings › Storage.";

    /// <summary>What a link to a note path that names no note in the Brain answers.</summary>
    public const string NotANote = "That is not a note in the Brain.";

    /// <summary>What a Brain write answers in a host that composes no Brain store for it.</summary>
    public const string NoBrainHere = "The Brain is not available in this host.";

    /// <summary>What a pickup answers in a host that composes no backlog to put the work in.</summary>
    public const string NoBacklogHere = "There is no backlog here to create a task in.";
}
