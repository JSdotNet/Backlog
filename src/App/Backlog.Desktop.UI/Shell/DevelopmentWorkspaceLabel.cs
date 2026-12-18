namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Which checkout this window was started from, registered by a host that runs out of one
/// (the web harnesses, a Debug desktop head) so the footer shows it in the version's place.
/// Deriving it is the host's business, not the shell's. Unregistered, the footer shows the version.
/// </summary>
/// <param name="Marker">The worktree folder, with its branch beside it when the branch does
/// not already say the same thing.</param>
public sealed record DevelopmentWorkspaceLabel(string Marker);
