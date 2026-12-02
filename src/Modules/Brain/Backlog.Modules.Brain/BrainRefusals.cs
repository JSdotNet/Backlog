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
}
